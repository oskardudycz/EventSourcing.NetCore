---
name: check-exercise
description: For trainers - check what Claude Code and Codex answer to an exercise's "Ask the agent" questions against the running workshop, and play an attendee through the exercise.
argument-hint: <exercise folder, such as e02_integration> [kafka|rabbitmq]
disable-model-invocation: true
---

Check the exercise `$ARGUMENTS` in `workshop/` against a running workshop. The first word is the exercise folder, such as `e02_integration` or `e10_incidents/incident-01`; the second, if given, is the broker, `kafka` by default.

1. Start the workshop with the exercise's scenario, named in its README's "Start" section, on fresh volumes, in a separate Compose project, so the trainer's own `eventsourcing_*` volumes stay untouched:

   ```shell
   export COMPOSE_PROJECT_NAME=workshop-check
   docker compose -f docker/docker-compose.yml --profile all --profile workshop down -v
   docker compose -f docker/docker-compose.yml --profile workshop build
   WORKSHOP_SCENARIO=<scenario> MESSAGING_BUS=<broker> docker compose -f docker/docker-compose.yml --profile workshop up -d --wait
   ```

   Build the images when the exercise or its scenario changed since the published images; otherwise set `ECOMMERCE_IMAGE_TAG` to the published tag and skip the build. Don't restart the workshop while the agents run: Kafka and Grafana LGTM keep no volumes, so a restart empties the topics and the traces.
2. Do what the exercise's tasks ask an attendee to do before "Ask the agent", such as a purchase, through the shop's HTTP API or the sandbox pages, and note the customer id. For a named customer, wait until the shopper has played them.
3. Ask both agents the README's questions, word for word:

   ```shell
   node .agents/check-exercise/ask.ts <exercise folder> --customer <customer id>
   ```

   `AGENTS=claude` or `AGENTS=codex` runs one of them; `SERVERS="grafana"` limits the MCP servers, as an incident asks for one server.
4. List each agent's calls and its answer, then the facts from the exercise's `SOLUTION.md` to check them against:

   ```shell
   node .agents/check-exercise/steps.ts TestResults/agent-checks/<run name>.q*.jsonl --exercise <exercise folder>
   ```

   Check every claim in each answer yourself against the running workshop: with `docker exec workshop-check-postgres-1 psql -U postgres`, the Tempo API at `localhost:3000/api/datasources/proxy/uid/tempo/api/search`, the Kafbat API at `localhost:8090/api/clusters/e-commerce/topics/<topic>/messages/v2`, the RabbitMQ management API and Loki, and tick off each fact under "Check its answer against these facts". A claim with no call behind it was made up or taken from the code.
5. Play an attendee, when the exercise is new or its tasks changed:

   ```shell
   node .agents/check-exercise/attendee.ts <exercise folder> <broker>
   node .agents/check-exercise/steps.ts TestResults/agent-checks/<exercise>.<broker>.attendee.jsonl
   ```

   It takes about 10 minutes and stops at $5; each question to Claude Code stops at $2. Check every change it suggests against the code and the running shop before taking it: an attendee without a browser misses what the UI shows.
6. Report, per question and per agent: right, wrong or made up, with the evidence. Then fix the docs. A session started in this folder can't read `SOLUTION.md`: the sample's agent config denies it, so attendees' agents can't spoil the exercises. List the `SOLUTION.md` fixes in the report, to make from a session started at the repository root.
   - a wrong answer from either agent becomes one more fact, on its own line, under "Check its answer against these facts" in the exercise's `SOLUTION.md`, with the call that shows it;
   - a question the agents can't answer becomes a fix in the exercise's README or in the sample's `AGENTS.md`;
   - a change the attendee suggests goes into the README once it is checked.
7. Clean up: `docker compose -f docker/docker-compose.yml --profile all --profile workshop down -v` with the same `COMPOSE_PROJECT_NAME`, and remove `TestResults/agent-checks` once the findings are in the docs.
