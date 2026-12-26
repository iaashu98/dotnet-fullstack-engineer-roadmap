# Networking for Backend Engineers

This course is designed for an experienced backend engineer who has used networking-enabled systems but wants to understand what the abstractions are hiding. The companion [Docker lab](lab/README.md) makes the first concepts observable with a .NET API and PostgreSQL.

The chapters are separate on purpose. Read in order the first time. For each one:

1. Start with the mental model. Say it back in your own words.
2. Draw the request path before running commands.
3. Run the experiment and observe from the client side.
4. Break one thing and name the first layer that failed.
5. Connect the result to a production system you know.

The goal is not to memorize port numbers. The goal is to look at a failing connection and know which question to ask next.

## Chapters

### Beginner: build the packet and address model

1. [The connection mental model](00-connection-mental-model.md)
2. [IP addresses and subnets](01-ip-addresses-and-subnets.md)
3. [Ethernet, ARP, and DHCP](02-ethernet-arp-dhcp.md)
4. [Routing](03-routing.md)
5. [TCP, UDP, and ports](04-tcp-udp-ports.md)
6. [DNS](05-dns.md)
7. [Firewalls and NAT](06-firewalls-and-nat.md)

### Intermediate: follow real application traffic

8. [TLS, HTTP, and load balancers](07-tls-http-load-balancing.md)
9. [Docker and Kubernetes networking](08-docker-kubernetes-networking.md)
10. [PostgreSQL, RabbitMQ, and backend behavior](09-postgres-rabbitmq-and-backend-behavior.md)
11. [AWS VPC mental model](10-aws-vpc.md)

### Advanced: production and hybrid paths

12. [EC2, ECS, and Lambda networking](11-aws-compute-networking.md)
13. [IIS and Windows server networking](12-iis-and-windows-networking.md)
14. [On-prem to AWS hybrid networking](13-hybrid-onprem-aws.md)
15. [Packet analysis and troubleshooting](14-packet-analysis-and-troubleshooting.md)
16. [Capstone: diagnose a service outage](15-capstone.md)

## The recurring model

Every chapter uses the same flow:

```text
application intent
  -> name resolution
  -> destination IP and port
  -> local network and route selection
  -> network policy / firewall
  -> transport connection
  -> TLS and application protocol
  -> service behavior
  -> return path
```

The flow is a debugging order, not a claim that every system has a separate box for every step. Some steps are cached, combined, proxied, or hidden by a cloud service.

## How this fits the roadmap

This handbook complements the repo's [Docker and ECS guide](../4.2-Docker-and-AWS-ECS/) and [RabbitMQ deep dive](../3.2-Distributed-Systems-and-MassTransit/02-RabbitMQ-Deep-Dive.md). Those guides teach the platforms and application patterns; this one makes the underlying network path explicit.

Start with the [Docker API-to-PostgreSQL lab](lab/README.md). It covers the first real connection and is used by several chapters. A Mac terminal is enough for the early chapters. Later chapters call out when you need a Windows host or AWS account.

Unless a chapter says otherwise, run its `docker compose` commands from the `4.4-Networking-for-Backend-Engineers/lab/` directory.

For AWS, read and draw the design before creating cloud resources. NAT gateways and other VPC resources may cost money. Check current pricing, use a disposable lab account if available, and clean up resources after a lab.

## How deep is this?

The beginner chapters explain the concepts without assuming network-engineer vocabulary. The intermediate chapters map those concepts onto containers and application protocols. The advanced chapters cover common production failure modes: connection pools, long-lived flows, asymmetric routing, NAT exhaustion, MTU problems, DNS caching, and cloud networking boundaries.

You do not need to understand every advanced detail before debugging ordinary service connectivity. You do need the basic model well enough to distinguish name resolution, routing, reachability, transport, TLS, and application errors.
