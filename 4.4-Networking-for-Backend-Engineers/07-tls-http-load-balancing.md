# 07 — TLS, HTTP, and load balancers

## Mental model: the network path can work while secure or application setup fails

For ordinary HTTPS over TCP, the broad order is:

```text
DNS -> TCP handshake -> TLS handshake -> HTTP request/response
```

The TCP port may accept connections while TLS fails. TLS can fail while HTTP has not yet been sent. An HTTP `401` proves something different: the request reached an HTTP server, which denied the credentials or permissions.

HTTP/3 uses QUIC over UDP, so the exact transport stack differs. The layer-by-layer diagnostic idea still applies.

## TLS identity

TLS encrypts traffic and lets the client verify the server's identity through certificates and trust roots. The URL hostname is checked against certificate names (SANs). SNI lets a client indicate the hostname during the TLS handshake so one IP can serve multiple TLS sites. ALPN can negotiate an application protocol such as HTTP/2.

Encryption without validating the server name and trust chain can protect bytes while failing to establish that they reached the intended service.

## Try it locally

The starter app is plain HTTP on loopback:

```sh
curl -v http://localhost:8080/messages
```

For a real TLS endpoint, inspect negotiation and certificates with:

```sh
openssl s_client -connect example.com:443 -servername example.com
curl -v https://example.com/
```

Do not normalize `curl -k` as a fix; it disables certificate verification and can hide a name or trust problem.

## Load balancers create connection boundaries

A load balancer is not always a transparent wire. An L4 balancer forwards transport flows; an L7 balancer understands HTTP and can route by hostname/path, terminate TLS, add headers, and choose healthy targets. Many architectures create two connections:

```text
client -> load balancer
load balancer -> backend
```

Each segment can have different source/destination IPs, ports, TLS settings, timeouts, and failure modes. The backend may see the balancer's address rather than the original client. Proxy headers can convey client metadata but must be trusted only from the proxy.

Health checks test a configured target and path. A target marked healthy may still fail a specific user request, and a failing health check can remove an otherwise reachable target.

## Senior backend lens

- Keepalive and connection pools reduce handshake overhead but affect failover and DNS changes.
- Align client, proxy, and server idle timeouts; mismatches often show as resets on reused connections.
- TLS termination changes where encryption ends. Decide whether the backend leg is encrypted and how the proxy authenticates the backend.
- Retries at clients, proxies, and service meshes can multiply. A single request may trigger several backend attempts.
- HTTP status codes identify application-layer outcomes; TCP success alone does not.

## Checkpoint

If TCP to `api.example.com:443` succeeds but certificate validation says the name is wrong, where did the failure occur? If the response is HTTP 403, which lower layers must already have worked?
