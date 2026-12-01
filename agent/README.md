# ForPost health agent

A small agent on Microsoft Agent Framework that reviews the server once a week. It connects to ForPost over MCP, takes only the tools that pass a two-lock gate (on its own allow list and declared read-only by the server, so today `container_status` and `diagnostics`), lets the model decide what to call, and sends three plain lines to Telegram: what is fine, what is degrading, what to do. It can read; it cannot change anything.

The model sits behind any OpenAI-compatible endpoint (OpenRouter by default), so the vendor is a setting. One run is one report; scheduling belongs to the host.

```
cp agent.env.example agent.env      # fill FORPOST_API_KEY, LLM_API_KEY, Telegram
docker build -t forpost-health-agent .
docker run --rm --network librechat_default --env-file agent.env forpost-health-agent --tools-only   # check the gate
docker run --rm --network librechat_default --env-file agent.env forpost-health-agent                # one report
```

Weekly, from the host crontab (Monday 08:47):

```
47 8 * * 1 docker run --rm --network librechat_default --env-file /opt/forpost-net/agent/agent.env forpost-health-agent
```
