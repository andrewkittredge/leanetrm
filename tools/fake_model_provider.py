"""A loopback fake of the Messages API for the page-assistant checks: synthetic recordings only, never a real provider.

It answers each request with the next scripted response and records every request it receives. A trap listener
stands for anything a request must never reach, such as a proxy named in the environment or a redirect target.
"""

from __future__ import annotations

import json
import socket
import threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from threading import Event
from typing import TYPE_CHECKING, Any

if TYPE_CHECKING:
    from tools.gas_balance_fee_fixture import BalanceFeeService

USAGE = {
    "input_tokens": 21,
    "cache_creation_input_tokens": 0,
    "cache_read_input_tokens": 0,
    "output_tokens": 9,
    "output_tokens_details": {"thinking_tokens": 0},
}


def event(name: str, data: dict[str, Any]):
    """One server-sent event named `name` with compact JSON `data`.

    Args:
        name: Event name.
        data: Event payload.

    Returns:
        The event text, ending in a blank line.
    """
    return f"event: {name}\ndata: {json.dumps(data, separators=(',', ':'))}\n\n"


def recording(
    model,
    stop="end_turn",
    usage: dict[str, int | str] | None = None,
    text: str | None = "ready",
):
    """A synthetic Messages stream in the documented event flow, ending at message_stop.

    Args:
        model: Model identifier the stream reports.
        stop: Stop reason of the final message delta.
        usage: Final usage; `USAGE` when omitted.
        text: Text of the single text block; no content block when None.

    Returns:
        The stream's server-sent event text.
    """
    return _message(model, "" if text is None else _text(0, text), stop, usage)


def tool_use(model: str, requests, text: str | None = None, usage=None):
    """A synthetic stream that stops to use tools.

    It has optional text, then a tool_use block for each (id, name, input) request, its input arriving as partial JSON
    split in two.

    Args:
        model: Model identifier the stream reports.
        requests: (id, name, input) tool requests, in order.
        text: Optional text block before the tool requests.
        usage: Final usage; `USAGE` when omitted.

    Returns:
        The stream's server-sent event text, stopping with `tool_use`.
    """
    blocks = "" if text is None else _text(0, text)
    for index, (identifier, name, arguments) in enumerate(
        requests, start=0 if text is None else 1
    ):
        spelled = json.dumps(arguments)
        blocks += (
            event(
                "content_block_start",
                {
                    "type": "content_block_start",
                    "index": index,
                    "content_block": {
                        "type": "tool_use",
                        "id": identifier,
                        "name": name,
                        "input": {},
                    },
                },
            )
            + "".join(
                event(
                    "content_block_delta",
                    {
                        "type": "content_block_delta",
                        "index": index,
                        "delta": {"type": "input_json_delta", "partial_json": part},
                    },
                )
                for part in (spelled[: len(spelled) // 2], spelled[len(spelled) // 2 :])
            )
            + event(
                "content_block_stop", {"type": "content_block_stop", "index": index}
            )
        )
    return _message(model, blocks, "tool_use", usage)


def _text(index: int, text: str):
    return (
        event(
            "content_block_start",
            {
                "type": "content_block_start",
                "index": index,
                "content_block": {"type": "text", "text": ""},
            },
        )
        + event(
            "content_block_delta",
            {
                "type": "content_block_delta",
                "index": index,
                "delta": {"type": "text_delta", "text": text},
            },
        )
        + event("content_block_stop", {"type": "content_block_stop", "index": index})
    )


def _message(model: str, blocks: str, stop: str, usage: dict[str, int | str] | None):
    final = USAGE if usage is None else usage
    start = {k: v for k, v in final.items() if k != "output_tokens_details"} | {
        "output_tokens": 1,
        "service_tier": "standard",
        "inference_geo": "global",
    }
    return (
        event(
            "message_start",
            {
                "type": "message_start",
                "message": {
                    "id": "msg_synthetic_test",
                    "type": "message",
                    "role": "assistant",
                    "model": model,
                    "content": [],
                    "stop_reason": None,
                    "stop_sequence": None,
                    "usage": start,
                },
            },
        )
        + blocks
        + event(
            "message_delta",
            {
                "type": "message_delta",
                "delta": {"stop_reason": stop, "stop_sequence": None},
                "usage": final,
            },
        )
        + event("message_stop", {"type": "message_stop"})
    )


def stream(body: str, release: Event | None = None, rest: str = ""):
    """A 200 event stream: `body`, then, once `release` is set, `rest`.

    Args:
        body: Event text written at once.
        release: Event that lets `rest` follow, waited for up to 30 seconds; None ends after `body`.
        rest: Event text written after `release` is set.

    Returns:
        A response function that writes the stream to a request handler.
    """

    def respond(handler):
        handler.send_response(200)
        handler.send_header("Content-Type", "text/event-stream")
        handler.end_headers()
        try:
            handler.wfile.write(body.encode())
            handler.wfile.flush()
        except OSError:
            return
        if release is not None:
            release.wait(timeout=30)
            try:
                handler.wfile.write(rest.encode())
            except OSError:
                pass

    return respond


def echo():
    """A synthetic recording served as the model the request names, for checks that cannot script the identifier.

    Returns:
        A response function that streams the recording to a request handler.
    """

    def respond(handler: BalanceFeeService):
        stream(recording(json.loads(handler.body)["model"]))(handler)

    return respond


def status(
    code: int, body: dict[str, dict[str, str] | str] | None = None, headers: tuple = ()
):
    """A response with status `code`, extra `headers` and an optional JSON `body`.

    Args:
        code: HTTP status code.
        body: JSON body; an empty body when None.
        headers: Extra (name, value) headers.

    Returns:
        A response function that writes the response to a request handler.
    """

    def respond(handler):
        payload = b"" if body is None else json.dumps(body).encode()
        handler.send_response(code)
        for name, value in headers:
            handler.send_header(name, value)
        handler.send_header("Content-Type", "application/json")
        handler.send_header("Content-Length", str(len(payload)))
        handler.end_headers()
        handler.wfile.write(payload)

    return respond


def scripted(spec: dict[str, Any], releases: dict[str, Any]):
    """A response a browser check names in JSON, served as the model the request names.

    It is `text`, a call for `tools` after optional text, or either held after its first content block until the
    release `hold` names is set.

    Args:
        spec: The named response: optional `text`, `tools` as [id, name, input] lists and `hold`.
        releases: Release events by name; a held response adds its own when missing.

    Returns:
        A response function that streams the scripted response to a request handler.

    Raises:
        ValueError: When `spec` has other keys, non-text `text` or malformed `tools`.
    """
    if (
        not isinstance(spec, dict)
        or not set(spec) <= {"text", "tools", "hold"}
        or not isinstance(spec.get("text", ""), str)
        or not all(isinstance(r, list) and len(r) == 3 for r in spec.get("tools", []))
    ):
        raise ValueError(
            "A scripted response names text, tools as [id, name, input] and an optional hold, and nothing else."
        )

    def respond(handler: BalanceFeeService):
        model = json.loads(handler.body)["model"]
        requests = [tuple(r) for r in spec.get("tools", [])]
        recorded = (
            tool_use(model, requests, text=spec.get("text"))
            if requests
            else recording(model, text=spec.get("text", ""))
        )
        if "hold" not in spec:
            return stream(recorded)(handler)
        cut = recorded.index("event: content_block_stop")
        stream(
            recorded[:cut],
            releases.setdefault(spec["hold"], threading.Event()),
            recorded[cut:],
        )(handler)

    return respond


class FakeProvider:
    """Serves scripted responses in order and records every request received."""

    def __init__(self):
        """Starts the fake on a loopback port with an empty script."""
        self.received = []
        self.script = []
        self.controlled = 0
        self.releases = {}
        self.server = ThreadingHTTPServer(("127.0.0.1", 0), _Handler)
        self.server.daemon_threads = True
        self.server.fake = self
        threading.Thread(target=self.server.serve_forever, daemon=True).start()
        self.controller = None

    @property
    def url(self):
        """The fake's loopback base URL."""
        return f"http://127.0.0.1:{self.server.server_port}"

    def respond(self, *responses):
        """Appends `responses` to the script, to be served in order.

        Args:
            *responses: Response functions, each serving one request.
        """
        self.script.extend(responses)

    def control(self):
        """A loopback listener for the browser checks, which run in another process.

        POST /respond appends the responses a JSON list names, POST /release/<name> lets a held one finish, and GET
        /state counts what was received and what is still scripted.

        Returns:
            The control listener's loopback base URL.
        """
        self.controller = ThreadingHTTPServer(("127.0.0.1", 0), _Control)
        self.controller.daemon_threads = True
        self.controller.fake = self
        threading.Thread(target=self.controller.serve_forever, daemon=True).start()
        return f"http://127.0.0.1:{self.controller.server_port}"

    def close(self):
        """Shuts down the fake and its control listener, if started."""
        for server in (self.server, self.controller):
            if server is not None:
                server.shutdown()
                server.server_close()


class _Handler(BaseHTTPRequestHandler):
    # Each response ends its connection, so an event stream needs no length.
    protocol_version = "HTTP/1.0"

    def log_message(self, *args):
        pass

    def do_POST(self):
        fake = self.server.fake
        self.body = body = self.rfile.read(int(self.headers.get("Content-Length", 0)))
        fake.received.append(
            {
                "method": self.command,
                "path": self.path,
                "headers": [(k.lower(), v) for k, v in self.headers.items()],
                "body": body,
            }
        )
        (
            fake.script.pop(0)
            if fake.script
            else status(
                500,
                {
                    "type": "error",
                    "error": {"type": "api_error", "message": "Unscripted request"},
                },
            )
        )(self)

    do_GET = do_PUT = do_DELETE = do_POST


class _Control(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def answer(self, code: int, body: dict[str, Any]):
        payload = json.dumps(body).encode()
        self.send_response(code)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(payload)))
        self.end_headers()
        self.wfile.write(payload)

    def do_GET(self):
        fake = self.server.fake
        if self.path != "/state":
            return self.answer(404, {})
        self.answer(
            200,
            {
                "received": len(fake.received),
                "controlled": fake.controlled,
                "waiting": len(fake.script),
            },
        )

    def do_POST(self):
        fake = self.server.fake
        body = self.rfile.read(int(self.headers.get("Content-Length", 0)))
        if self.path == "/respond":
            try:
                responses = [scripted(spec, fake.releases) for spec in json.loads(body)]
            except (ValueError, TypeError):
                return self.answer(400, {})
            fake.respond(*responses)
            fake.controlled += len(responses)
            return self.answer(200, {"controlled": fake.controlled})
        if self.path.startswith("/release/") and len(self.path) > len("/release/"):
            fake.releases.setdefault(
                self.path[len("/release/") :], threading.Event()
            ).set()
            return self.answer(200, {})
        self.answer(404, {})


class Trap:
    """Counts the connections that must never be made."""

    def __init__(self):
        """Starts counting connections to a loopback listening socket."""
        self.socket = socket.socket()
        self.socket.bind(("127.0.0.1", 0))
        self.socket.listen(16)
        self.connections = 0
        threading.Thread(target=self._accept, daemon=True).start()

    @property
    def url(self):
        """The trap's loopback URL."""
        return f"http://127.0.0.1:{self.socket.getsockname()[1]}"

    def _accept(self):
        while True:
            try:
                connection, _ = self.socket.accept()
            except OSError:
                return
            self.connections += 1
            connection.close()

    def close(self):
        """Closes the listening socket."""
        self.socket.close()
