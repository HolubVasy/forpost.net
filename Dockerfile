# ForPost.NET - the ASP.NET Core port of ForPost.
# Same runtime model as the Python original: the app runs as the non-root user
# `forpost` (member of the host docker group, so it can use a mounted docker
# socket); read-only/whitelist commands drop to `forpost-ro` via sudo. Base
# tools baked in: bash, git, gh, docker CLI + compose plugin.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/ForPost/ForPost.csproj src/ForPost/
RUN dotnet restore src/ForPost/ForPost.csproj
COPY src/ src/
RUN dotnet publish src/ForPost/ForPost.csproj -c Release -o /out --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# GID of the host's docker group, so the mounted /var/run/docker.sock works:
#   docker compose build --build-arg DOCKER_GID=$(getent group docker | cut -d: -f3)
ARG DOCKER_GID=999
ENV DEBIAN_FRONTEND=noninteractive

RUN set -eux; \
    apt-get update; \
    apt-get install -y --no-install-recommends bash git curl ca-certificates gnupg sudo; \
    install -m 0755 -d /etc/apt/keyrings; \
    distro="$(. /etc/os-release && echo $ID)"; codename="$(. /etc/os-release && echo $VERSION_CODENAME)"; \
    curl -fsSL "https://download.docker.com/linux/${distro}/gpg" | gpg --dearmor -o /etc/apt/keyrings/docker.gpg; \
    echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.gpg] https://download.docker.com/linux/${distro} ${codename} stable" \
        > /etc/apt/sources.list.d/docker.list; \
    curl -fsSL https://cli.github.com/packages/githubcli-archive-keyring.gpg | gpg --dearmor -o /etc/apt/keyrings/githubcli.gpg; \
    echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/githubcli.gpg] https://cli.github.com/packages stable main" \
        > /etc/apt/sources.list.d/github-cli.list; \
    apt-get update; \
    apt-get install -y --no-install-recommends docker-ce-cli docker-compose-plugin gh; \
    rm -rf /var/lib/apt/lists/*

# Two users, as in the original:
#  - forpost: runs the app + full-access commands; member of the docker group.
#  - forpost-ro: runs read-only/whitelist commands; in the forpost GROUP (shared
#    workspace) but NOT the docker group, and as a different uid it cannot read
#    forpost's /proc/1/environ or owner-only secrets.
RUN set -eux; \
    if ! getent group "${DOCKER_GID}" >/dev/null; then groupadd -g "${DOCKER_GID}" docker; fi; \
    useradd -m -s /bin/bash forpost; \
    usermod -aG "$(getent group ${DOCKER_GID} | cut -d: -f1)" forpost; \
    useradd -m -d /home/forpost-ro -s /usr/sbin/nologin -g forpost forpost-ro; \
    printf 'Defaults env_keep += "GITHUB_TOKEN GH_TOKEN"\nforpost ALL=(forpost-ro) NOPASSWD: ALL\n' > /etc/sudoers.d/forpost-ro; \
    chmod 0440 /etc/sudoers.d/forpost-ro; \
    visudo -cf /etc/sudoers.d/forpost-ro

WORKDIR /app
COPY --from=build /out/ /app/
COPY whitelist.config /app/whitelist.config

ENV WHITELIST_PATH=/app/whitelist.config \
    WORKSPACE_ROOT=/home/forpost/workspace \
    LOGS_DIR=/home/forpost/logs \
    RESTRICTED_COMMAND_USER=forpost-ro \
    ASPNETCORE_URLS=http://+:8000 \
    ASPNETCORE_FORWARDEDHEADERS_ENABLED=true \
    DOTNET_NOLOGO=1

# /home/forpost 0710: forpost-ro may traverse but not list. workspace 2770
# (setgid): shared between both users. logs 0700: only forpost.
RUN mkdir -p /home/forpost/workspace /home/forpost/logs \
    && chown -R forpost:forpost /home/forpost /app \
    && chmod 0710 /home/forpost \
    && chmod 2770 /home/forpost/workspace \
    && chmod 0700 /home/forpost/logs

USER forpost
EXPOSE 8000

HEALTHCHECK --interval=30s --timeout=5s --start-period=10s --retries=3 \
    CMD curl -fsS http://localhost:8000/health || exit 1

ENTRYPOINT ["dotnet", "/app/ForPost.dll"]
