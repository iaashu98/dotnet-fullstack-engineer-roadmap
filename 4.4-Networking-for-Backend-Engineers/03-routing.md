# 03 — Routing

## Mental model: a route is a next-hop decision

A router does not need a map of every machine. It compares the destination IP with its route table and chooses the best matching destination range and a next hop or interface. The packet moves one hop at a time.

Routing answers: **where should this packet go next?** It does not answer whether a firewall permits it or whether the destination process is listening.

## Longest-prefix match

If multiple routes match, IP routing normally chooses the most specific (longest-prefix) route. For destination `10.20.3.25`, a route for `10.20.3.0/24` is preferred over `10.20.0.0/16`, which is preferred over `0.0.0.0/0`, assuming the routes are otherwise valid.

The default route is the fallback for destinations without a more specific entry. A missing default route can make local services work while external destinations fail.

## One packet, multiple route decisions

The client checks its own routes to reach the destination. Each router then makes another decision. A response also needs a route back. A one-way route is not a working connection.

```text
client -> default gateway -> transit/router -> server subnet
client <- default gateway <- transit/router <- server subnet
```

If the response takes a different path, a stateless firewall or a device expecting symmetric flows can drop it. Stateful gateways track sessions, but routing still needs to return traffic to the correct endpoint.

## Observe a route on macOS

```sh
route -n get default
route -n get 1.1.1.1
traceroute 1.1.1.1
```

`route -n get` shows the local next-hop decision. `traceroute` can reveal some intermediate hops, but routers and firewalls may suppress its probes. Asterisks do not prove that application traffic is blocked.

In Docker, `docker network inspect <network-name>` shows which containers join a network and its configured subnet. Docker's bridge network includes routing and address translation rules managed for the containers.

## Failure experiment

From the API container, verify that `db` resolves and that TCP `db:5432` works. Then stop PostgreSQL. The route and address may still exist, but the destination has stopped accepting database connections. This separates route availability from listener availability.

For AWS, a subnet's associated route table decides where traffic goes. A local VPC route lets subnets communicate at the IP routing layer, but security groups can still deny the connection. An internet gateway is a route target; attaching one alone does not make every instance internet reachable.

## Senior backend lens

- Route propagation and overlapping CIDRs are common sources of hybrid-network failures.
- A route to the destination is not enough if the return route points elsewhere.
- A VPN can show “up” while a specific prefix is missing from one side's route table.
- Proxies, load balancers, and NAT create new flow endpoints. Debug each connection segment rather than imagining one uninterrupted client-to-database socket.
- In Kubernetes, pod/service routing is implemented by CNI and service proxying. The mental question is still “what is the next hop for this destination?”

## Checkpoint

Given routes `10.0.0.0/8 -> A`, `10.20.0.0/16 -> B`, and `0.0.0.0/0 -> C`, which target receives `10.20.4.9`? What additional facts do you need before declaring the application connection healthy?
