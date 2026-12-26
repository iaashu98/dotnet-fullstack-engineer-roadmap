# 01 — IP addresses and subnets

## Mental model: an address plus a neighborhood

An IP address identifies a network interface for IP communication. A subnet is a range of addresses that share a network prefix. A host uses its own address and prefix length to decide whether a destination is local or must be sent to a router.

An address by itself does not say whether a service is reachable. Reachability also depends on routes, firewalls, listeners, and a working return path.

## CIDR without memorization

CIDR writes an IPv4 address with a prefix length, such as `10.20.0.0/16`. The `/16` says the first 16 of 32 bits identify the network. The remaining 16 bits vary within that range.

```text
10.20.0.0/16   contains 65,536 IPv4 addresses
10.20.1.0/24   contains 256 IPv4 addresses
10.20.1.0/28   contains 16 IPv4 addresses
```

The count is `2^(32 - prefix)`. A larger prefix number means fewer addresses. The CIDR block has to align on the right boundary for the prefix; `10.20.1.7/24` describes the same range as `10.20.1.0/24`, though network tools often normalize it.

For traditional IPv4 subnets, some addresses are reserved for network and broadcast behavior. AWS reserves additional addresses in each subnet. Do not use the raw count as a promise of assignable hosts.

Common private IPv4 ranges are `10.0.0.0/8`, `172.16.0.0/12`, and `192.168.0.0/16`. Private ranges can be reused in separate networks, but overlapping ranges make later routing and hybrid connectivity difficult.

## How a host decides local versus routed

Suppose a machine is `10.0.1.10/24`. Its local range is `10.0.1.0` through `10.0.1.255`. A destination `10.0.1.20` is considered local; `10.0.2.20` is outside that range, so the host sends the packet to a router (usually its default gateway).

The same destination address can be local in one environment and remote in another because each interface has its own address and prefix. Containers, VPNs, VPCs, and laptops can all have different views.

## Important special addresses

- `127.0.0.1` is IPv4 loopback: traffic stays in the current host or network namespace.
- `::1` is IPv6 loopback.
- `0.0.0.0` is often used as a server bind address meaning “listen on all local IPv4 interfaces.” It is not a normal remote destination.
- `0.0.0.0/0` is the IPv4 default route: use it for destinations not matched by a more specific route.
- `169.254.0.0/16` is IPv4 link-local space; it is not normally routed across networks.

`localhost` in a container means that container. It does not mean the Mac, another container, or an AWS host.

## Experiment: plan a tiny network

On paper, take `10.20.0.0/16` and split it into:

```text
10.20.1.0/24  web tier
10.20.2.0/24  app tier
10.20.3.0/24  database tier
```

For each range, identify its first and last IPv4 address. Check that the ranges do not overlap. Then answer: if an app at `10.20.2.15` calls a database at `10.20.3.25`, are they on the same subnet? What device or virtual router must forward the packet?

Use the current Docker lab to inspect actual interface addresses:

```sh
docker compose exec api hostname -i
docker compose exec api ip addr
docker network ls
```

If the image lacks `ip`, use `docker network inspect <network-name>` from the host. The exact IPs are assigned dynamically; use service names in application configuration instead of hard-coding them.

## Senior backend lens

- Plan CIDRs with future peering, VPN, office, and partner networks in mind. A collision can make a correct route impossible to express unambiguously.
- Every replica, task, and interface consumes address capacity. In ECS `awsvpc`, each task needs an IP from its subnet.
- A hostname can resolve to IPv4 and IPv6 records. A client may choose one address family and fail even when the other works.
- Public/private is not a property of an IP alone. It depends on the address range and the network's routing and translation design.

## Checkpoint

Given `10.20.2.15/24` and destination `10.20.3.25`, say which part makes the destination remote. Then explain why putting both in the same VPC does not by itself guarantee the app can connect to the database.
