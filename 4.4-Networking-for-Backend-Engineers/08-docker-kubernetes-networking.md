# 08 — Docker and Kubernetes networking

## Mental model: containers are processes with separate network views

A container is not a tiny independent computer, but it gets an isolated network namespace: its own interfaces, routes, and loopback. The host connects these namespaces through virtual interfaces and virtual networks. Docker configures bridge networking and address translation so containers and host-published ports can communicate.

`localhost` is always local to the current network namespace. This one rule explains many “works on my laptop, fails in the container” problems.

## Docker Compose service discovery

Compose creates a project network by default. Services on that network can normally resolve each other by service name. In the starter lab:

```text
API container --DNS name db--> PostgreSQL container
API uses db:5432
Mac uses localhost:5433
```

The `ports` setting publishes a host-side port and forwards it to a container-side port. `EXPOSE` in an image is metadata; it does not by itself publish a port to your host. Container-to-container access normally uses the container port and service name.

Inspect the setup:

```sh
docker network ls
docker network inspect <compose-network-name>
docker compose ps
docker compose exec api getent hosts db
```

The project network name usually has a project prefix. Select the one shown by `docker network ls`.

## Experiment: prove namespace boundaries

1. On the Mac, request `http://localhost:8080/diag`.
2. From the API container, resolve `db` and probe `db:5432`.
3. From the API container, try `localhost:5433`. It should not mean the Mac's published PostgreSQL port.
4. Stop `db` and compare DNS resolution with TCP behavior.

This proves that the host-to-container port mapping and the API-to-database connection are separate paths.

## Kubernetes uses the same mental model with more layers

- A **Pod** has a network identity and its containers share that Pod network namespace.
- A **Service** gives a stable virtual address and DNS name in front of changing Pods.
- A **CNI plugin** configures Pod networking and cross-node connectivity.
- Service routing sends traffic to a ready endpoint; exact implementation depends on the cluster and data plane.
- **Ingress** or a Gateway commonly handles north-south HTTP traffic into the cluster; it is not the same thing as a Service.

Debug from the caller Pod: resolve the service name, inspect the Service and endpoints, test the destination port, then check NetworkPolicy and application behavior. A healthy Pod does not prove that a Service has a ready endpoint or that a policy permits the caller.

## Senior backend lens

- Container IPs are ephemeral. Use service discovery, not hard-coded IPs.
- Published ports create an exposure boundary; bind only the host interfaces you intend to expose.
- Docker Desktop on macOS runs container networking through a Linux VM, so packet captures on the Mac may not show every container-to-container packet.
- Kubernetes adds indirection: DNS can resolve while the Service has no endpoints; a Pod can be Ready while the app's external path fails.
- Service meshes and proxies add separate TCP connections and policy points. Identify which side of the proxy produced the error.

## Checkpoint

Why does the API use `db:5432`, while a database tool on the Mac would use `localhost:5433`? In Kubernetes, what does a Service provide that a Pod IP does not?
