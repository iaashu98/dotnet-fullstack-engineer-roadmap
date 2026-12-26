# 02 — Ethernet, ARP, and DHCP

## Mental model: local delivery versus routed delivery

IP addresses describe where traffic is going across networks. Ethernet or Wi-Fi addresses (MAC addresses) deliver a frame on the current local link. A host does not need the database's MAC address when the database is several routers away. It needs the MAC address of the next hop on its own link.

That distinction explains a common packet-capture surprise: the destination IP can remain the remote server while the destination MAC changes at every routed hop.

## ARP: “who has this nearby IPv4 address?”

When an IPv4 host needs to send to a local IP, it checks its ARP cache for the local link-layer address. If it has no entry, it broadcasts an ARP request. The owner replies with its MAC address and the sender caches the mapping for a while.

For a remote destination, the host normally resolves the default gateway's MAC, then sends the IP packet to the gateway in an Ethernet frame. ARP does not resolve DNS names and does not discover a remote server's MAC across the internet. IPv6 uses Neighbor Discovery rather than ARP.

## DHCP: how a machine learns its network settings

DHCP commonly provides a leased IP address, subnet mask/prefix, default gateway, and DNS resolver. The basic IPv4 exchange is often summarized as Discover, Offer, Request, Acknowledge. The client can keep the lease and renew it; it does not necessarily ask from scratch on every boot.

If a laptop has an IP but the wrong gateway or DNS server, the local link can look healthy while off-subnet connections or name lookups fail.

## Observe your Mac

```sh
ifconfig
route -n get default
arp -an
```

Look for the interface address and netmask, default router, and cached nearby IP-to-MAC entries. These commands show the Mac's network namespace, not the internal interfaces of Docker containers.

In Docker Desktop, containers run inside a Linux VM. The Mac and that VM are separate network endpoints even though Docker Desktop makes port forwarding feel local.

## Practical exercise

1. Run `arp -an` and find your default gateway if it has a cache entry.
2. Ping the gateway, then inspect ARP again. (Some networks block ping, so a missing ping reply is not proof the gateway is down.)
3. Compare a nearby local address with an internet IP: the local target may get an ARP entry; a remote target normally will not. The gateway's MAC is the local next hop.
4. In the Docker lab, compare the API container's address with the Mac's address. Explain why `localhost` inside the API does not refer to the Mac.

## Senior backend lens

ARP, DHCP, and Ethernet are usually not the first tools for a cloud app incident, but they matter when a VM, office network, or on-prem server has a strange local configuration. In cloud networks, the provider abstracts the physical Ethernet fabric but the host still has virtual interfaces, IP configuration, and next-hop behavior.

ARP problems can look like intermittent connectivity on a local network. DHCP lease conflicts or stale network settings can produce an address that looks valid but belongs to the wrong device. Do not assume every network problem is an application firewall rule.

## Checkpoint

Explain why an API on a remote subnet sends a frame to its gateway's MAC address while the IP packet is addressed to the database. Then say what DHCP contributes before the API can make that decision.
