# 10 — AWS VPC mental model

## Mental model: a VPC is an IP network you configure from managed building blocks

Think of a VPC as your logically isolated network address space. Subnets divide that space into ranges in individual Availability Zones. Route tables choose next hops. Gateways connect to other networks. Security groups and network ACLs filter traffic at different boundaries.

These resources do not replace the networking fundamentals. They are AWS's controls for the same questions: what address, what next hop, what allowed flow, and what return path?

AWS's [VPC basics](https://docs.aws.amazon.com/vpc/latest/userguide/vpc-subnet-basics.html) and [route table guide](https://docs.aws.amazon.com/vpc/latest/userguide/VPC_Route_Tables.html) describe the core model.

## Draw before clicking

Example learning layout (the addresses are illustrative):

```text
VPC 10.20.0.0/16
  public subnets:  10.20.1.0/24, 10.20.11.0/24 (one per AZ)
  app subnets:     10.20.2.0/24, 10.20.12.0/24
  database subnets:10.20.3.0/24, 10.20.13.0/24
```

Plan ranges so they do not overlap with office, VPN, partner, or other VPC ranges. Each AWS subnet belongs to one Availability Zone, though a VPC spans Availability Zones in a Region.

Typical traffic design:

```text
Internet -> internet-facing ALB in public subnets
ALB -> app tasks/instances in private app subnets
app -> RDS in private database subnets
private app -> approved outbound services through NAT or VPC endpoints
```

## “Public subnet” is shorthand, not a magic switch

A subnet is commonly called public when its route table has a route to an Internet Gateway. For an IPv4 instance to communicate directly with the internet, it also needs suitable public addressing and security rules. Attaching an Internet Gateway to a VPC by itself does not open every instance.

A private subnet generally has no direct route for unsolicited internet ingress. If private workloads need outbound IPv4 internet access, their route may target a NAT Gateway in a public subnet. NAT gateways can incur charges; check current pricing before creating them.

## The three main controls

1. **Route table:** where should the packet go? For example, local VPC routes, `0.0.0.0/0 -> IGW`, or `0.0.0.0/0 -> NAT Gateway`.
2. **Security group:** is this interface allowed to send/receive this flow? Security groups are stateful and support allow rules.
3. **Network ACL:** is this subnet boundary allowed to pass the packet? NACLs are stateless and support numbered allow/deny rules.

The route can exist while the security group blocks traffic. The security group can allow traffic while the target has no listener. A subnet NACL can block reply packets. Check all three independently. [AWS security-group/NACL comparison](https://docs.aws.amazon.com/vpc/latest/userguide/infrastructure-security.html)

## Follow the API-to-RDS flow

Suppose an app task reaches `orders-db.internal:5432`:

1. VPC DNS resolves the name to an RDS private address.
2. The app subnet route table has a local route for the VPC CIDR.
3. The app security group allows egress, and the DB security group allows inbound TCP `5432` from the app security group.
4. The DB is listening and accepts the database protocol and credentials.
5. Stateful security groups permit response traffic; the subnet route returns it to the app.

“Same VPC” does not imply every port is open. “Private IP” does not mean no route. “Security group allows” does not imply a listener exists.

## Practical study loop

Use the [AWS Networking Workshop: VPC Fundamentals](https://catalog.workshops.aws/networking/en-US/foundational/fundamentals) after you can draw the flow above. Before creating resources in your own account, inspect prerequisites, costs, and cleanup instructions. The local Docker lab teaches the service-name and port parts without creating cloud resources.

## Senior backend lens

- CIDR planning is a long-lived architecture choice; overlapping address space complicates VPNs, peering, and migration.
- Use security-group references for service-to-service rules when the architecture supports them, instead of broad CIDRs.
- VPC endpoints can let workloads reach supported AWS services without a general internet path.
- Availability Zones and subnet capacity matter for scaling and failover; each resource can consume addresses.
- VPC Flow Logs show accepted/rejected flow metadata, not HTTP request bodies or complete packet contents.

## Checkpoint

For app `10.20.2.15` and RDS `10.20.3.25`, state the route decision, the app-to-db security-group rule, the listener port, and one reason the connection could still fail after the rule is correct.
