# 09 — PostgreSQL, RabbitMQ, and backend behavior

## Mental model: a client library speaks a protocol over a transport connection

Your application does not connect to “a database” as an abstract idea. It resolves a name, opens a transport connection, negotiates the service protocol, authenticates, then sends messages with application meaning.

For PostgreSQL, TCP `5432` is common. For RabbitMQ's AMQP clients, TCP `5672` is common. Their management interfaces are separate services/ports. A reachable management UI does not prove that AMQP clients can connect.

## PostgreSQL path

```text
.NET process -> DNS db -> TCP db:5432
 -> PostgreSQL startup/authentication
 -> SQL messages and results
```

The starter lab's `/diag` reports DNS, TCP, and a PostgreSQL query separately. `/messages` reads rows. Break hostname, listener availability, and password separately; note which earlier checks stay green.

Connection pools reuse physical TCP connections. Many SQL commands may use one connection; each query does not necessarily repeat DNS or TCP setup. Pool limits also cap concurrent sessions. A pool timeout may mean every connection is busy or stuck, not that the database port is unreachable.

## RabbitMQ path

```text
.NET publisher -> DNS rabbitmq -> TCP rabbitmq:5672 -> AMQP login/vhost
 -> exchange/routing/queue -> consumer connection and delivery
```

The publisher and consumer may each have separate long-lived TCP connections. AMQP channels multiplex logical work over a connection, so a broker connection can be healthy while a queue binding, routing key, permission, or consumer behavior is wrong.

Use a broker management UI to inspect queues and connections, but test the AMQP port from the actual caller container. RabbitMQ documents `5672` for ordinary AMQP and `15672` for its management UI/API when enabled: [RabbitMQ networking](https://www.rabbitmq.com/docs/networking).

## Failure ladder

| Observation | Likely layer reached |
| --- | --- |
| Unknown broker/database host | Name resolution failed |
| TCP timeout/refusal | DNS may have succeeded; transport path or listener failed |
| TCP connects, protocol handshake fails | Transport works; TLS or service protocol/config is wrong |
| Authentication/vhost/permission error | Service protocol reached; identity or authorization failed |
| SQL query error / unroutable message | Network and protocol connection work; application semantics need inspection |

## Timeouts, retries, and pools are networking concerns too

Timeouts should have a budget across DNS, connect, TLS, protocol setup, and request execution. Retries should account for whether an operation is safe to repeat. A retry storm can consume sockets and overload a recovering dependency.

Separate connection timeout, command/request timeout, and overall request deadline. A timeout while opening a socket differs from a timeout waiting for a query or broker response.

## Senior backend lens

- Measure connection establishment separately from query/message latency.
- Track active/idle pool size, pool wait time, connection age, resets, and server-side session counts.
- Long-lived connections improve efficiency but can pin old DNS addresses or be cut by idle timeouts/NAT state expiry.
- Backpressure is part of healthy networking: bounded queues, consumer concurrency, and timeouts prevent one slow dependency from exhausting the app.
- Do not “fix” every network error with longer timeouts; distinguish slow service from a blackholed path.

## Exercise

Make a table with four independent experiments: wrong hostname, closed port, wrong password, and wrong database/queue. Record `/diag`, `curl -v`, container logs, and service logs. For each, write the first failing layer and one piece of evidence.
