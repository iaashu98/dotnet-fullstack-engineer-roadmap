# Lab 1 — .NET API to PostgreSQL through Docker

This lab makes the first networking concepts visible: service DNS, IP addresses, TCP ports, container network namespaces, and the difference between a working connection and a successful database query.

## Start

From the repository root:

```sh
cd 4.4-Networking-for-Backend-Engineers/lab
docker compose up --build
```

In another terminal:

```sh
curl -s http://localhost:8080/
curl -s http://localhost:8080/diag
curl -s http://localhost:8080/messages
curl -v http://localhost:8080/messages
```

`/diag` reports DNS resolution for `db`, a TCP connection attempt to `db:5432`, and a PostgreSQL query. The first request may catch PostgreSQL while it is starting; retry after a few seconds.

## Connection map

```text
your Mac                       Docker network
curl -> localhost:8080 -> .NET API -> db:5432 -> PostgreSQL
```

The API uses Docker service DNS (`db`) and PostgreSQL's container port (`5432`). PostgreSQL is also published on your Mac at `localhost:5433`. The API does not use that host mapping.

## Experiments

### 1. Compare a working and missing DNS name

```sh
docker compose exec api bash -lc 'getent hosts db'
docker compose exec api bash -lc 'getent hosts no-such-service'
```

The first should return the database container's private address. The second should fail. The lookup must run from the API container because your Mac does not share Docker's service DNS view.

### 2. Compare container and host ports

```sh
docker compose exec api bash -lc 'timeout 2 bash -c "</dev/tcp/db/5432" && echo TCP-open || echo TCP-closed'
docker compose exec api bash -lc 'timeout 2 bash -c "</dev/tcp/db/5433" && echo TCP-open || echo TCP-closed'
```

`5432` is PostgreSQL's port between containers. `5433` is the host-side published port; it is not the target port inside the Docker network.

### 3. Stop PostgreSQL

```sh
docker compose stop db
curl -s http://localhost:8080/diag
docker compose start db
```

DNS can still resolve `db`, while TCP and the PostgreSQL query fail. A name resolving does not prove a service is available.

### 4. Use a bad hostname

Stop the regular API and start a temporary one with a misspelled database host:

```sh
docker compose stop api
docker compose run --rm --service-ports -e DB_HOST=missing-db api
```

Call `curl -s http://localhost:8080/diag` from another terminal. DNS should fail before TCP can connect. Stop the temporary API with Ctrl+C, then restore the regular one:

```sh
docker compose up -d api
```

### 5. Use a bad password

```sh
docker compose stop api
docker compose run --rm --service-ports -e DB_PASSWORD=wrong-password api
```

Call `/diag` again. DNS and TCP should succeed, but PostgreSQL authentication should fail. Stop the temporary API with Ctrl+C and restore it with `docker compose up -d api`.

## Cleanup and logs

```sh
docker compose logs -f api db
docker compose down
```

`docker compose down -v` also deletes the local database volume and its data.

## What this lab does not cover

This is the first connection exercise, not the whole course. RabbitMQ, subnet routing, real firewall rules, AWS VPC resources, IIS, and hybrid connectivity are covered in the [chapter handbook](../README.md). The chapters say when a concept is only simulated locally and when an AWS account or Windows host is required.
