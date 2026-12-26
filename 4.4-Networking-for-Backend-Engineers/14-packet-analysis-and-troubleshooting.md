# 14 — Packet analysis and troubleshooting

## Mental model: logs say what software thinks; packets show what crossed an interface

Application logs describe code and protocol outcomes. System tools show resolver and socket state. Packet captures show packets visible at a chosen interface. Cloud flow logs summarize network flows and allow/deny outcomes. These views complement each other; none is the whole truth.

The best capture point is usually the caller or a boundary where the failing traffic is expected to pass. A packet absent from one capture may have been hidden by a different interface, VM, encryption layer, or capture filter.

## A practical order of operations

1. Confirm the exact destination configured by the failing process.
2. Resolve the name from that process's environment.
3. Check the selected route.
4. Test TCP to the exact port (or the relevant UDP behavior).
5. Inspect listener and firewall/security rules.
6. Test TLS and application protocol.
7. Capture packets if the evidence still leaves ambiguity.

This order avoids starting with a large packet capture before you know what flow to filter for.

## Useful commands

### macOS

```sh
dig +short db.example.internal
route -n get 10.20.3.25
nc -vz db.example.internal 5432
lsof -nP -iTCP:5432 -sTCP:LISTEN
sudo tcpdump -ni en0 'host 10.20.3.25 and tcp port 5432'
```

Use the actual interface from `ifconfig`; it may not be `en0`. Capturing on `lo0` can show Mac loopback traffic. Docker Desktop's Linux VM may mean container-to-container traffic is not visible in the same capture.

### Linux container or host

```sh
getent hosts db
ip route get 10.20.3.25
ss -lntp
nc -vz db 5432
tcpdump -ni any 'host 10.20.3.25 and tcp port 5432'
```

Some minimal containers lack these tools. Run tools from an approved diagnostic container on the same network or inspect the host/cloud telemetry; do not assume a missing command means networking failed.

### Windows

```powershell
Resolve-DnsName db.example.internal
Test-NetConnection db.example.internal -Port 5432
Get-NetTCPConnection -State Listen
Get-NetRoute
```

## Read a TCP capture

- Repeated SYN with no SYN-ACK: no visible response; investigate route, filtering, destination, and return path.
- RST after SYN: something actively rejected the connection; often no listener or an explicit reject.
- SYN, SYN-ACK, ACK: TCP established. Continue to TLS/application inspection.
- Established connection then retransmissions: packet loss, path issue, congestion, or a silent drop may be involved.
- FIN: orderly close. RST: abrupt reset or rejection.

These patterns depend on capture location and filtering. A load balancer or proxy can accept TCP while the backend connection fails separately.

## TLS and encrypted payloads

For HTTPS, a capture usually still reveals DNS (if not encrypted), IPs, ports, timing, packet sizes, and handshake metadata. HTTP bodies are encrypted. Use `openssl s_client` or application-side TLS logs to inspect certificate and negotiation errors. Do not treat inability to read encrypted HTTP as missing traffic.

## AWS evidence

Use [VPC Flow Logs](https://docs.aws.amazon.com/vpc/latest/userguide/flow-log-records.html) to see accepted/rejected flow metadata at configured scopes, then correlate with security-group/NACL/routes and target logs. Flow logs do not tell you the full HTTP request or why application code returned 500. Reachability Analyzer can help reason about configured AWS network paths but does not prove the running application protocol is healthy.

## Senior backend lens

- Capture narrowly: known source, destination, protocol, and port. Broad captures can contain sensitive data and overwhelm analysis.
- Establish timestamps across app, proxy, host, and cloud logs; clock skew can make a healthy sequence appear out of order.
- Consider connection reuse. A capture started after a pool opened may not contain DNS or the TCP handshake.
- Look at retransmissions and RTT, not just whether “packets exist.”
- TLS or message payloads may be sensitive. Use approved access and retention practices.

## Checkpoint

If you see a completed TCP handshake followed by a TLS alert, what has been proven? If a capture on the Mac shows no Docker-internal packets, what alternative capture point would you choose?
