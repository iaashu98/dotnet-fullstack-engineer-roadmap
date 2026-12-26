# 05 — DNS

## Mental model: names are a directory, not a live socket

DNS maps names to records such as IPv4 addresses (A), IPv6 addresses (AAAA), aliases (CNAME), or other service metadata. The client asks a configured resolver; the resolver may use cache or query DNS servers. The result is data with a lifetime, not a permanent connection to a server.

DNS answers “what address or service information belongs to this name?” It does not test whether that address is routable, whether a port is open, or whether the service is healthy.

## A lookup has several possible caches

Results may be cached by the browser/runtime, operating system, local resolver, container runtime, or application connection pool. The DNS record's TTL influences cache behavior, but not every layer honors it identically. A process holding an existing TCP connection may not do a new lookup for each request.

This is why “I changed DNS but the app still uses the old server” can happen. Check which resolver the failing process uses, what it currently answers, and whether the app is reusing old connections.

## Names can mean different things in different places

`db` can resolve inside a Docker Compose network and fail on your Mac. A private AWS hostname can resolve inside a VPC and not from the public internet. Split-horizon DNS may return different answers inside and outside a corporate network.

Always ask: **from which client and resolver was this lookup made?** A laptop lookup does not prove that an ECS task, Lambda function, or on-prem server sees the same answer.

## Observe

On macOS:

```sh
dig +short example.com
dig example.com A
dig example.com AAAA
```

Inside the lab API container:

```sh
docker compose exec api getent hosts db
docker compose exec api getent hosts missing-db
```

The first should return a container address; the second should fail. Compare that with `/diag` after changing the API's `DB_HOST` to `missing-db`.

## Failure shapes

- **NXDOMAIN / unknown host:** name does not exist in the resolver view, or a search-domain/typo issue exists.
- **Empty or unexpected answer:** wrong record type, stale record, split-DNS difference, or wrong resolver.
- **Correct IP, timeout:** DNS succeeded; check route and filtering next.
- **Correct IP, connection refused:** DNS succeeded and a device responded; check the listener and port.
- **Intermittent wrong backend:** multiple records, load balancing, stale caches, or unhealthy targets may be involved.

## Senior backend lens

- TTL and caching interact with failover, blue/green deployments, and connection pools.
- Search domains can turn a short name into an unexpected fully qualified name.
- `localhost` is usually resolved locally and does not mean a service discovery mechanism.
- Kubernetes service names are DNS names, but their returned address and the later service routing step depend on cluster networking.
- DNS success is necessary for many name-based client connections but is not a health check.

## Checkpoint

Why can `db` resolve in the API container but fail on the Mac? Why can a DNS record change while a long-lived API connection continues to the old server?
