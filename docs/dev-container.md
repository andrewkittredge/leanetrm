# Development container

`.devcontainer/` gives VS Code a container with the [README Quickstart](../README.md#quickstart)
toolchains for working on this tree: the .NET SDK pinned in `global.json`, the
Node version in `.node-version`, Python 3.12, stock PostgreSQL 19 and Google
Chrome. It holds
toolchains only; the source is your checkout and you build it inside the
container.

PostgreSQL is installed in the same container, not run as a second service. The
preview launcher and its checks create their own throwaway cluster from the
installed binaries and never connect to an existing database, so there is no
long-lived development database to configure.

For running the preview without editing code, the
[preview container](preview-container.md) is the smaller route.

## Use

1. Install Docker and the VS Code Dev Containers extension.
2. Open the repository and run **Dev Containers: Reopen in Container**. On
   Windows, see [Line endings](#line-endings) first.
3. Run the task **Preview (dev container)** (**Terminal → Run Task**), or in a
   container terminal:

   ```sh
   python3 tools/run_preview.py --pg-bin /usr/lib/postgresql/19/bin --dotnet /usr/bin/dotnet --port 8080
   ```

4. Open `http://127.0.0.1:8080` once the log prints `PREVIEW_URL=http://127.0.0.1:8080`.

Ctrl+C in the task's terminal stops the app and removes its database. The
launcher's other options, including `--check`, take the same two paths. For the
browser checks, add `--browser-check --browser "$CHROME_BIN"`; see
[Browser](#browser).

The task in `.vscode/tasks.json` names the container's toolchain paths and does
not run on a host without them.

## Address and port

The preview keeps its [loopback boundary](implementation.md): it refuses any
request whose Host is not exactly `127.0.0.1:8080`. VS Code forwards container
port 8080 to the host's loopback, and `devcontainer.json` requires the same
host port number, so:

- Use `127.0.0.1` in the browser. `http://localhost:8080` is refused with 403.
- Free host port 8080 before starting. VS Code reports the port as unavailable
  instead of forwarding another one, which the preview would refuse.

## Line endings

The build needs LF line endings, as described for the
[preview container](preview-container.md#build-context). A Windows checkout made
with `core.autocrlf=true` has CRLF files. On Windows, either open a checkout
made with `git clone -c core.autocrlf=false`, or use **Dev Containers: Clone
Repository in Container Volume**, which checks out inside the container and is
also faster than a folder shared from Windows.

Build outputs (`bin/`, `obj/`, `web/dist/`, `web/node_modules/`) land in the
checkout. Do not build the same folder on the host and in the container.

## Browser

The image holds Google Chrome at `/usr/bin/google-chrome`, which `CHROME_BIN`
names. It is for the launcher's `--browser` options and the
frontend checks that read `CHROME_BIN`; it runs headless, as the image has no
display.

The checks start Chrome with its sandbox on. The sandbox creates user
namespaces, which Docker's default seccomp profile allows only in a container
that has `CAP_SYS_ADMIN`, so `devcontainer.json` adds that capability. Without
it Chrome aborts at start. The `ubuntu` user does not hold the capability and
the image has no `sudo`; a root process in the container, such as
`docker exec -u root`, does hold it and can mount filesystems there.

## Claude Code

The container installs the Claude Code extension for VS Code. It does not
install the `claude` command for container terminals. Sign in once inside the
container. The sign-in, settings and session history live in the
`leanetrm-claude-config` Docker volume mounted at `/home/ubuntu/.claude`, which
`CLAUDE_CONFIG_DIR` selects, so they survive a rebuild and stay out of the
checkout. Remove the volume with `docker volume rm leanetrm-claude-config` to
discard them.

The extension is not pinned; VS Code installs its current release.

VS Code's own Chat view has a separate Claude agent that is not this
extension. On first use it asks to download its agent SDK into
the VS Code server's data directory. The `leanetrm-vscode-agent-sdks` volume
keeps that download at `/home/ubuntu/.vscode-server/data/agent-host/sdk-cache`,
so it is asked for once per SDK version and not after every rebuild. The path is
VS Code's, not a documented contract; if it moves, the volume goes unused and
the download is asked for again.

VS Code installs the container's extensions in the background after the window
opens. Closing or reloading the window before they finish cancels the install,
and it resumes the next time the container is opened.

## Image

`.devcontainer/Dockerfile` pins the same SDK and Node images by digest as
`deploy/preview.Dockerfile`; change them together, and with `global.json` and
`.node-version`. PostgreSQL 19 comes from the PGDG archive, authenticated by the
checked-in `tools/ci/pgdg.asc`, at the archive's current 19.x version. Google
Chrome comes from Google's archive, authenticated by the checked-in
`.devcontainer/google-linux-signing-key.asc`, at the archive's current stable
version; it is not pinned. The container runs as the base image's unprivileged `ubuntu` user.

## Verification

Run on 2 December 2026 with Docker 29.8.0 on Windows 11 (linux/amd64):

| Check | Result |
| --- | --- |
| `docker build -f .devcontainer/Dockerfile` | Built; .NET SDK 10.0.402, Node 24.22.0, Python 3.12.3, PostgreSQL 19.0, Google Chrome 158.0.8127.107, user `ubuntu` |
| The task's command, in the image with an LF checkout mounted from Windows | Built the app and printed `PREVIEW_URL=http://127.0.0.1:8080` |
| `GET /` at `http://127.0.0.1:8080/` inside the container | 200 |
| `GET /` at `http://localhost:8080/` inside the container | 403 |
| A new volume mounted at `/home/ubuntu/.claude` in the rebuilt image | Owned by `ubuntu` and writable |
| A new volume mounted at the agent SDK cache path in the rebuilt image | The cache and each directory above it under `/home/ubuntu/.vscode-server` owned by `ubuntu` and writable |
| Headless Chrome printing a page's DOM, in the image with Docker's default settings | Chrome aborted at start |
| The same with `--cap-add=SYS_ADMIN` | Printed the page |
| `apt-get update` as root in the image | Read the Ubuntu, PGDG and Google archives without error |

Not run: the Claude Code extension's sign-in, the agent SDK download being
found again after a rebuild, VS Code's port forwarding, VS Code applying the
added capability on a rebuild, the launcher's `--check` and `--browser-check` suites with
this browser, the frontend checks that read `CHROME_BIN` and a CRLF checkout. The first
start took several minutes with the checkout shared from Windows.
