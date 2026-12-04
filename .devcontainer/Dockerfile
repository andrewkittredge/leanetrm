# Development container: the README Quickstart's toolchains for working on this
# tree. It holds no application build. See docs/dev-container.md.

# The Node version in .node-version, as in deploy/preview.Dockerfile; keep them in step.
FROM node:24.22.0-bookworm-slim@sha256:91acba91b842bec0bf7ea6f5e09c644c7ccad72c4996ed9616d861d1c7cd60d4 AS node

# The SDK pinned in global.json, as in deploy/preview.Dockerfile; keep them in step.
FROM mcr.microsoft.com/dotnet/sdk:10.0.402-noble@sha256:747cbade5bfd918a175ac32f8f1d931edec2c7d0d5397a3de72eaef1ac1f66d2
ENV DEBIAN_FRONTEND=noninteractive DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
# Stock PostgreSQL 19 from the PGDG archive, authenticated by the checked-in key.
# The launcher creates its own cluster, so the package must not create one.
COPY tools/ci/pgdg.asc /usr/share/postgresql-common/pgdg/apt.postgresql.org.asc
RUN printf '%s\n' 'Types: deb' 'URIs: https://apt.postgresql.org/pub/repos/apt' 'Suites: noble-pgdg' \
    'Components: main 19' 'Signed-By: /usr/share/postgresql-common/pgdg/apt.postgresql.org.asc' \
    > /etc/apt/sources.list.d/pgdg.sources && \
    apt-get update && \
    apt-get install --no-install-recommends -y postgresql-common python3 tzdata && \
    sed -i 's/^#\?create_main_cluster.*/create_main_cluster = false/' /etc/postgresql-common/createcluster.conf && \
    apt-get install --no-install-recommends -y postgresql-19 && \
    rm -rf /var/lib/apt/lists/*
# Google Chrome for the launcher's --browser options, at the current stable
# version from Google's archive, authenticated by the checked-in key.
COPY .devcontainer/google-linux-signing-key.asc /usr/share/keyrings/google-linux-signing-key.asc
RUN printf '%s\n' 'Types: deb' 'URIs: https://dl.google.com/linux/chrome/deb/' 'Suites: stable' \
    'Components: main' 'Architectures: amd64' 'Signed-By: /usr/share/keyrings/google-linux-signing-key.asc' \
    > /etc/apt/sources.list.d/google-chrome.sources && \
    apt-get update && \
    apt-get install --no-install-recommends -y google-chrome-stable && \
    rm -rf /var/lib/apt/lists/*
ENV CHROME_BIN=/usr/bin/google-chrome
COPY --from=node /usr/local/bin/node /usr/local/bin/node
COPY --from=node /usr/local/lib/node_modules /usr/local/lib/node_modules
RUN ln -s ../lib/node_modules/npm/bin/npm-cli.js /usr/local/bin/npm && \
    ln -s ../lib/node_modules/npm/bin/npx-cli.js /usr/local/bin/npx
# The mount points of the Claude Code configuration volume and of the volume for
# the agent SDKs that VS Code's chat downloads. A new volume takes this
# ownership, and the VS Code server must own the directories above its cache.
RUN install -d -o ubuntu -g ubuntu /home/ubuntu/.claude \
    /home/ubuntu/.vscode-server \
    /home/ubuntu/.vscode-server/data \
    /home/ubuntu/.vscode-server/data/agent-host \
    /home/ubuntu/.vscode-server/data/agent-host/sdk-cache
# The base image's unprivileged user; PostgreSQL refuses to run as root.
USER ubuntu
