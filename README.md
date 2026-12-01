# ForPost.NET

ForPost is a remote MCP server that gives an AI assistant a command-line tunnel into a VPS: the model calls a tool, a shell command runs on the server, stdout, stderr and the exit code come back. It executes and returns, with no retries and no rollback; all reasoning stays on the caller's side. Safety comes from three per-call modes (read-only, whitelist, full-access), privilege separation between two OS users, scoped secrets, bounded output and an audit log.

This repository is the C# / ASP.NET Core port of the Python original, [HolubVasy/forpost](https://github.com/HolubVasy/forpost), built on the official MCP C# SDK. It keeps the same tools, the same JSON contract, the same environment variables and the same security model, so either implementation can serve the same connector. One tool is new: `container_status`, a fixed, read-only container health report designed to be handed to an unattended agent that must never get full-access.

The design rule carried over from the original: one service layer orchestrates every request, and both transports (MCP tools and REST endpoints) are thin adapters over it, so they cannot drift. Expected failures travel as result values with a status code and a message, and each transport translates them once at its edge.

## Tools

| Tool | What it does |
|------|--------------|
| `execute_command` | Run a shell command synchronously (mode required, timeout clamped) |
| `run_async`, `job_status`, `job_kill` | Long tasks as background jobs, output followed by offset |
| `read_file_tool`, `write_file_tool`, `delete_file_tool` | Bounded file access inside the workspace (writes need full-access) |
| `diagnostics` | One-call health snapshot of the server itself |
| `container_status` | State, health, restarts and recent log errors of every container (new) |
| `reset` | Clear ForPost's own state: jobs, logs, workspace |

Resource `forpost://manual` carries the full reference; the initialize result carries the short manual.

## Layout

```
src/ForPost
  Application/     ForPostService - the single orchestration point
  Commands/        modes, policy (allowlist), privilege, process runner, tail buffer
  Jobs/            background jobs with capped logs and retention
  Files/           workspace confinement (segment-wise, symlink-aware) and file ops
  Logging/         audit trail (redacted, self-trimming) and app log
  Security/        API key, Google OAuth bearer, rate limit, /mcp guard
  Health/          diagnostics probes
  Containers/      container_status
  Mcp/ Rest/       the two transports
agent/ForPost.HealthAgent  weekly read-only health agent on Microsoft Agent Framework
tests/ForPost.Tests  xUnit: unit tests, both transports end to end, the agent's tool gate
```

## Run

```
cp .env.example .env        # set API_KEY at least
DOCKER_GID=$(getent group docker | cut -d: -f3) docker compose up -d --build
```

Connect an MCP client to `http://<host>:8000/mcp` with the header `X-API-Key`. `docker-compose.prod.yml` runs it next to the original on the shared reverse-proxy network under its own name (`forpost-net`).

Tests: `dotnet test ForPost.slnx`.

## The health agent

`agent/` holds a small Microsoft Agent Framework agent that connects to this server over MCP, takes only `container_status` and `diagnostics` (its own allow list AND the server's read-only annotation must both agree), and once a week sends three plain lines to Telegram: what is fine, what is degrading, what to do. See `agent/README.md`.
