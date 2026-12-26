# 04 — TCP, UDP, and ports

## Mental model: transport gets bytes to the right conversation

An IP address gets traffic to a network interface. A transport protocol and port get it to the right listener or conversation on that host.

For a TCP client connection, the flow is identified by protocol plus source IP/port and destination IP/port. The client typically chooses a temporary source port; the server listens on a configured destination port such as PostgreSQL `5432` or HTTPS `443`.

```text
TCP 10.0.2.15:49152 -> 10.0.3.25:5432
```

Port `5432` does not identify PostgreSQL globally. It identifies a listener on that destination address. Another host can also listen on `5432`.

## TCP: a reliable ordered byte stream

TCP first establishes state with a three-way handshake: SYN, SYN-ACK, ACK. It then carries an ordered byte stream, retransmits lost data, applies flow control, and closes or resets the connection later.

TCP does not know that one byte range is an HTTP request or SQL query. The application protocol defines message boundaries and meaning on top of the byte stream.

- **Connection refused / RST:** a host or device responded that the connection is not accepted, often because no listener exists at that address and port.
- **Timeout:** the handshake or later traffic did not receive a usable response in time. Common causes include silent filtering, a bad route, a dead endpoint, or packet loss.
- **Established:** the transport handshake worked. Authentication and application behavior can still fail.

Firewalls may actively reject or silently drop. So these descriptions are patterns, not guarantees.

## UDP: datagrams without TCP's connection handshake

UDP sends independent datagrams and does not promise delivery, ordering, or retransmission. DNS commonly uses UDP, but may use TCP for some replies and other cases. Applications decide how to handle loss and retries. QUIC uses UDP underneath while implementing reliable stream behavior itself.

“UDP is faster” is too simple. The right protocol depends on application semantics, latency, loss, and implementation. UDP still has ports and can still be filtered.

## Listener versus client

A server process binds a local address and port, then listens. A client opens a connection to that listener. Binding to `127.0.0.1` limits a listener to local traffic; binding to `0.0.0.0` usually listens on all IPv4 interfaces. Host firewall rules and cloud security rules can still block remote clients.

To inspect the lab API on macOS:

```sh
lsof -nP -iTCP:8080 -sTCP:LISTEN
nc -vz localhost 8080
```

To check from the API container toward PostgreSQL:

```sh
docker compose exec api bash -lc 'timeout 2 bash -c "</dev/tcp/db/5432" && echo open || echo closed'
```

The second test runs from the actual caller's network namespace. A successful test proves that some TCP listener accepted a connection at that destination; it does not prove credentials, schema, or query correctness.

## Ports and practical habits

| Service | Common port | What the port test does not prove |
| --- | ---: | --- |
| HTTP | TCP 80 | That the route, host header, or application route is correct |
| HTTPS | TCP 443 | That TLS certificate validation succeeds |
| PostgreSQL | TCP 5432 | That database authentication or SQL works |
| RabbitMQ AMQP | TCP 5672 | That broker credentials, vhost, exchange, or queue are correct |
| RabbitMQ management UI | TCP 15672 | That AMQP is reachable; this is a separate listener |

Treat ports as configuration, not magic. Document which side listens, which side initiates, protocol, expected source, and whether TLS is enabled.

## Senior backend lens

- A connection pool holds established TCP sockets. Rotating DNS does not necessarily move existing pooled connections to new IPs.
- Short connection lifetimes can exhaust ephemeral ports or create high handshake and TLS costs.
- Large numbers of half-open or `TIME_WAIT` sockets can matter under connection churn; first find the actual bottleneck before tuning OS settings.
- A single TCP connection serializes bytes in order. Packet loss can delay later bytes behind a missing earlier segment (head-of-line blocking).
- A “port open” probe says little about application health. Use protocol-aware checks as well.

## Checkpoint

Explain what a TCP SYN test confirms, what it does not confirm, and why a PostgreSQL password error is evidence that several lower layers already worked.
