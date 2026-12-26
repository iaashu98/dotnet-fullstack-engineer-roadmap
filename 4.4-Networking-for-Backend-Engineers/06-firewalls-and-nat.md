# 06 — Firewalls and NAT

## Mental model: routing chooses a path; policy decides whether traffic may use it

Imagine routing as choosing a road and a firewall as a checkpoint on that road. The route can be correct while the checkpoint blocks traffic. A firewall can allow a flow that still fails because no service listens at the destination.

Rules commonly consider source, destination, protocol, port, and direction. Some systems also consider identity, network interface, application, or connection state.

## Stateful and stateless filtering

A stateful firewall tracks an allowed connection. If the client is permitted to initiate TCP toward the database, reply packets for that tracked connection are normally permitted automatically.

A stateless filter evaluates packets independently. It may need rules for both request and response directions, including client ephemeral ports. A correct inbound allow rule alone may still leave replies blocked.

AWS security groups are stateful and attach to network interfaces/resources. Network ACLs are stateless and apply at subnet boundaries. This difference is why copying a security-group rule into a NACL without considering the return path can break connections.

## NAT changes the address view

Network Address Translation rewrites IP addresses and sometimes ports as traffic crosses a boundary. Common uses:

- **SNAT:** change the source address, often so private clients share an egress address.
- **DNAT / port forwarding:** change the destination address or port, often to send an external port to an internal service.

NAT is not itself a firewall policy, although a NAT device often tracks connections and may be deployed alongside filtering. A successful NAT mapping does not prove the application is healthy.

In the Docker lab, the host mapping `127.0.0.1:5433 -> db-container:5432` forwards a host-side port to a container-side listener. The API uses `db:5432` directly on the Docker network and does not traverse the host mapping.

In AWS, a NAT gateway lets private-subnet workloads initiate outbound IPv4 connections through an egress path. It does not make those private workloads accept unsolicited inbound connections from the internet.

## Failure experiment

Use `/diag` and compare these cases:

1. Bad `DB_HOST`: DNS fails.
2. Stop PostgreSQL: DNS can succeed, TCP cannot establish to a listener.
3. Set `DB_PASSWORD` wrong: DNS and TCP work, PostgreSQL rejects authentication.

This lab does not yet add a packet-dropping firewall rule. In a real environment, a silent drop often appears as a timeout; use flow logs, firewall logs, or a packet capture to see where the traffic disappears.

## AWS flow review

For app-to-database traffic, write the rule in one sentence:

```text
Allow TCP from the app's security group to the database's security group on 5432.
```

Then check routes and subnet ACLs separately. Avoid “open everything” rules as a debugging shortcut; they hide the missing dependency and expand exposure.

## Senior backend lens

- NAT tables and connection-tracking tables have finite capacity. High connection churn can exhaust ports or state entries.
- Source NAT can make many workloads appear as one address to a downstream firewall. That can complicate allowlists and attribution.
- Security groups allow traffic at an interface; they do not create a route or listener.
- The most useful rule records intent: caller identity or CIDR, destination, protocol, port, direction, and owner.

## Checkpoint

Explain why (a) an AWS security group can allow an app-to-db request while a route is missing, and (b) a request can reach a destination while its reply is blocked by a stateless network ACL.
