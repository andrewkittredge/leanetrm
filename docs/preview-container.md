# Preview container

`deploy/preview.Dockerfile` packages the [README Quickstart](../README.md#quickstart)
in one image: stock PostgreSQL 19, Python and the built application on the same
pinned .NET runtime image and unprivileged user as the hosted release image. A
build stage compiles the application with the SDK pinned in `global.json`; the
SDK is not in the final image. Starting a container runs `tools/run_preview.py`,
which creates its own throwaway PostgreSQL cluster seeded with synthetic data.

It is a local preview only. It is not the hosted release image
(`deploy/Dockerfile`), holds no durable data and is not a production deployment.

## Use

```sh
docker build -f deploy/preview.Dockerfile -t leanetrm-preview .
docker run --rm -it -p 127.0.0.1:8080:8081 leanetrm-preview
```

Open `http://127.0.0.1:8080` once the log prints `PREVIEW_URL=http://127.0.0.1:8080`.
Ctrl+C or `docker stop` stops the app and removes its database; the container
keeps nothing.

Arguments after the image name are passed to the launcher, for example the
[regional currency examples](regional-seed.md):

```sh
docker run --rm -it -p 127.0.0.1:8080:8081 leanetrm-preview --with-regional-seed
```

The image fixes `--pg-bin`, `--dotnet`, `--port 8080` and `--no-build`. It holds
the interactive preview's builds only: no .NET SDK, Node, browser or check
projects, so the launcher's `--check` and browser options are not supported in it.

The runtime image reference in `deploy/preview.Dockerfile` is a copy of the one
in `deploy/Dockerfile`; change both together.

## Address and port

The preview keeps its [loopback boundary](implementation.md): the API listens on
`127.0.0.1:8080` inside the container and refuses any request whose connection is
not loopback or whose Host is not exactly `127.0.0.1:8080`. A relay in the
container forwards port 8081 to that listener, which is why the published
mapping is `127.0.0.1:8080:8081`.

- Use `127.0.0.1` in the browser. `http://localhost:8080` is refused with 403.
- Keep host port 8080. Another host port changes the Host header and is refused.
- Publish on the host's loopback (`-p 127.0.0.1:...`). Preview sign-in is
  simulated: anyone who reaches the port can select any test persona, and the
  relay makes every connection look local to the API. `-p 8080:8081` would offer
  that to the network.

## Build context

The build needs LF line endings: the web build and the migrations are checked
with them. A Windows checkout made with `core.autocrlf=true` has CRLF files and
fails in the web build step. Build from a checkout made with
`git clone -c core.autocrlf=false`, or from WSL.

Base images are pinned by digest. PostgreSQL 19 comes from the PGDG archive,
authenticated by the checked-in `tools/ci/pgdg.asc`, at the archive's current
19.x version; the exact package versions that CI installs are a separate
contract in [CI dependencies](ci-dependencies.md).

## Verification

Run on 1 December 2026 with Docker 29.8.0 on Windows 11 (linux/amd64), from an
LF checkout:

| Check | Result |
| --- | --- |
| `docker build -f deploy/preview.Dockerfile` | Built; 885 MB image running as uid 1654 |
| Start, then `GET /` with Host `127.0.0.1:8080` | 200 |
| `GET /` with another Host | 403 |
| `docker stop` | Launcher removed its database and exited 0 |
| `--with-regional-seed` | Regional seed passed; `GET /` 200 |
| Build from a CRLF checkout | Fails in `npm run build`, as described above |

Host port 8080 was in use, so these requests went to a container published on
another host port with the Host header set explicitly. An earlier build of this
file on the SDK image was reached from a browser address, `http://127.0.0.1:8080/`
(200) and `http://localhost:8080/` (403). The launcher's `--check` suites were
not run in the container.
