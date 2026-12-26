# 13 — On-prem to AWS hybrid networking

## Mental model: two separately managed networks need a shared path and shared meaning

An on-prem server and an AWS workload are not connected just because a VPN or circuit says “up.” Each side must know how to route the other's address ranges, security controls must allow the flow, DNS must give each side an address it can reach, and the service must listen.

```text
on-prem host -> on-prem router/firewall -> VPN or private circuit
 -> AWS VPN/TGW/VGW routing -> VPC subnet -> target interface/service
```

The response needs the reverse path. The VPN is one link in the chain.

## Address planning first

List the CIDRs for office, data center, VPN clients, VPCs, and partner networks. They should not overlap. If both sides call `10.0.0.0/8` “local,” a router cannot infer which `10.1.2.3` you mean without translation or more specific design.

Write routes in both directions. For example:

```text
AWS VPC route: on-prem CIDR -> VPN/TGW attachment
on-prem route: VPC CIDR -> VPN device/private circuit
```

Then record firewall/security rules, protocols, ports, and expected source addresses after any NAT.

## VPN and private circuit are not the same design

A Site-to-Site VPN commonly establishes encrypted IPsec tunnels over an existing internet path. Dynamic routing (often BGP) or static routes exchange/define reachable prefixes. AWS Direct Connect is a dedicated private connection, but it does not encrypt traffic by default; encryption is a separate design question. AWS documents Direct Connect encryption options [here](https://docs.aws.amazon.com/directconnect/latest/UserGuide/encryption-in-transit.html).

The exact topology may involve a virtual private gateway, transit gateway, customer gateway, or other routing hub. Learn the packet flow and route ownership before memorizing AWS service names.

## DNS crosses administrative boundaries

An on-prem application may need to resolve private AWS service names; AWS workloads may need to resolve internal corporate names. DNS forwarding or resolver endpoints can connect those views. A VPN may carry IP packets correctly while DNS still returns a public address or no record.

Test lookup from both sides. Record the resolver, query name, answer, and whether the answer is reachable from that side.

## SmartCOMM application

For a real SmartCOMM flow, create a table from its deployment/integration documentation:

| Caller | Destination | Protocol/port | Direction | Name resolution | TLS/auth |
| --- | --- | --- | --- | --- | --- |
| (actual component) | (actual service) | (documented) | (initiated by) | (DNS view) | (documented mode) |

Do not guess ports from product name alone. A deployment can use different components, versions, and integration patterns. Once the flow is documented, debug it using the same chain: DNS → route → policy → listener → TLS/protocol → application response.

## Advanced failure patterns

- **Asymmetric routing:** request and reply traverse different stateful devices; one side drops the flow.
- **MTU / path MTU:** small packets work but larger TLS or application messages stall due to fragmentation/PMTU issues.
- **NAT identity:** the receiver sees a translated address different from the caller's private IP; allowlists must use the observed source.
- **BGP prefix issue:** tunnel is established but a needed route is absent, withdrawn, or advertised to only one side.
- **DNS split view:** a name resolves differently on-prem and in AWS.
- **Overlapping CIDR:** route selection cannot unambiguously reach the intended peer.

## Checkpoint

What does “VPN tunnel is up” prove? List at least five separate things that still must work for an on-prem process to query a private AWS database.
