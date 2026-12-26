# 00 — The connection mental model

## The picture to keep in your head

Think of a service call as a delivery with several independent questions:

1. **Who am I?** Which process and network interface is sending?
2. **Where is the destination?** What IP address did the name resolve to?
3. **Which service there?** Which transport protocol and port?
4. **How do I get there?** Which local route and next hop?
5. **May this traffic pass?** Which firewall or network policy applies?
6. **Did the other side answer?** Did TCP connect, or did UDP get a response?
7. **Can we speak securely?** Did TLS validate the peer and establish encryption?
8. **Does the application understand me?** Did HTTP, PostgreSQL, or AMQP accept the request?
9. **Can the answer get back?** Is the reverse path allowed and usable?

This is the core model. A DNS lookup is not a connection. A TCP connection is not a successful login. A successful login is not proof that all later requests will be healthy.

## One API-to-database call, unfolded

Your code might say `Host=db;Port=5432`. The libraries and operating system turn that into a sequence:

```text
configuration says db:5432
 -> resolver asks for db; Docker DNS returns a container IP
 -> client selects a local source IP and ephemeral source port
 -> route lookup chooses the container network interface
 -> policy checks whether this source may reach destination port 5432
 -> TCP handshake establishes a byte stream
 -> PostgreSQL startup/authentication messages travel over that stream
 -> SQL request and result travel over the established connection
```

The SQL library usually hides most of this. When the call fails, the error gives clues about how far the request got. `UnknownHostException` suggests name lookup. `Connection refused` suggests an address was reached but the port rejected the connection. A timeout suggests no useful response arrived. A PostgreSQL password error means the network path worked far enough to reach PostgreSQL's authentication stage.

These are clues, not proofs. A firewall can reject immediately or silently drop packets; an application may rewrite an underlying error. Confirm with an observation from the same host or container as the failing client.

## The envelope model

On a network, data is wrapped in layers. An HTTP request is bytes in a TCP stream; TCP segments travel inside IP packets; IP packets travel in local link-layer frames. Each router removes the incoming link-layer envelope and makes a new one for the next link. The IP packet usually continues across that hop; NAT can rewrite its IP addresses and ports.

TLS changes the application payload by encrypting it. A network capture can still show addresses, ports, timing, and packet sizes, while the HTTP contents are hidden unless the capture is decrypted.

This is a useful model, not a perfect picture of every modern protocol. HTTP/3 uses QUIC over UDP, and proxies or service meshes can terminate and create separate connections.

## A connection is directional traffic plus a return path

When an API connects to a database, think about both directions:

```text
API source IP:ephemeral-port -> DB IP:5432   (new connection)
DB IP:5432 -> API source IP:ephemeral-port   (reply traffic)
```

The client usually chooses a temporary source port. A stateful firewall tracks the connection and permits replies. A stateless filter may need explicit rules for both directions. Routing must also lead replies back to the API.

## First experiment

From the lab directory, start the local app and request diagnostics:

```sh
docker compose up --build
curl -s http://localhost:8080/diag
```

Before reading the JSON, draw two separate connections:

```text
your Mac -> API container:8080
API container -> db container:5432
```

They have different clients, destinations, routes, and failure points. Then stop PostgreSQL and request `/diag` again. Which steps still succeed? Which first step changes?

## Senior backend lens

- A request may reuse an existing pooled TCP connection. A successful API call might not perform DNS lookup or a new handshake at all.
- Retries can turn a small outage into a connection storm. Bound them and include timeout budgets.
- A healthy process can be unreachable; a reachable process can be unhealthy; a healthy downstream can still be blocked by credentials or protocol configuration.
- For every service dependency, document the caller, destination name, port/protocol, network boundary, timeout, retry behavior, and expected failure signal.

## Checkpoint

Explain, without saying only “the network is down,” how each differs:

- name does not resolve;
- TCP gets a refusal;
- TCP times out;
- TLS rejects a certificate;
- PostgreSQL reports bad credentials.

If you can place each failure on the sequence above, continue to IP addresses and subnets.
