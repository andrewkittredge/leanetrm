# Local synthetic preview: the README Quickstart in one image. Not the hosted
# release image (deploy/Dockerfile) and not a production deployment.
#
#   docker build -f deploy/preview.Dockerfile -t leanetrm-preview .
#   docker run --rm -it -p 127.0.0.1:8080:8081 leanetrm-preview
#
# Then open http://127.0.0.1:8080. See docs/preview-container.md.

FROM node:24.22.0-bookworm-slim@sha256:91acba91b842bec0bf7ea6f5e09c644c7ccad72c4996ed9616d861d1c7cd60d4 AS web
WORKDIR /web
COPY web/package.json web/package-lock.json ./
RUN npm ci --ignore-scripts
COPY web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0.402-noble@sha256:747cbade5bfd918a175ac32f8f1d931edec2c7d0d5397a3de72eaef1ac1f66d2 AS build
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
# The same path as the final stage, so build outputs name no other location.
WORKDIR /home/app/leanetrm
COPY . .
COPY --from=web /web/dist web/dist
# The projects the launcher builds for the interactive preview, including the
# regional preset's seed tool.
RUN for project in src/OpenEtrm.Api src/OpenEtrm.Worker tools/OpenEtrm.Seed; do \
        dotnet restore "$project" --locked-mode && dotnet build "$project" --no-restore || exit 1; \
    done

# The hosted release image's runtime (deploy/Dockerfile); keep the two in step.
FROM mcr.microsoft.com/dotnet/aspnet:10.0.13-noble@sha256:d5633778c754e89a386882eddf8dbee6942447a8a4b8267c19cf1e1158d0b0ac
ENV DEBIAN_FRONTEND=noninteractive DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
# Stock PostgreSQL 19 from the PGDG archive, authenticated by the checked-in key.
# The launcher creates its own cluster, so the package must not create one.
COPY tools/ci/pgdg.asc /usr/share/postgresql-common/pgdg/apt.postgresql.org.asc
RUN printf '%s\n' 'Types: deb' 'URIs: https://apt.postgresql.org/pub/repos/apt' 'Suites: noble-pgdg' \
        'Components: main 19' 'Signed-By: /usr/share/postgresql-common/pgdg/apt.postgresql.org.asc' \
        > /etc/apt/sources.list.d/pgdg.sources && \
    apt-get update && \
    apt-get install --no-install-recommends -y postgresql-common python3 socat tzdata && \
    sed -i 's/^#\?create_main_cluster.*/create_main_cluster = false/' /etc/postgresql-common/createcluster.conf && \
    apt-get install --no-install-recommends -y postgresql-19 && \
    rm -rf /var/lib/apt/lists/*
# The image's unprivileged user, as in the release image; PostgreSQL refuses to run as root.
USER 1654:1654
WORKDIR /home/app/leanetrm
COPY --from=build --chown=1654:1654 /home/app/leanetrm .
# The preview accepts only loopback connections addressed to 127.0.0.1:8080.
# Port 8081 relays the container's published port to it; publish it on the
# host's loopback only, as 127.0.0.1:8080.
EXPOSE 8081
ENTRYPOINT ["/bin/sh", "-c", "socat TCP-LISTEN:8081,fork,reuseaddr TCP:127.0.0.1:8080 & exec python3 tools/run_preview.py --pg-bin /usr/lib/postgresql/19/bin --dotnet /usr/bin/dotnet --port 8080 --no-build \"$@\"", "preview"]
