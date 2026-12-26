# 12 — IIS and Windows server networking

## Mental model: IIS is a listener plus site-selection rules

An IIS website is not just “a folder that serves HTTP.” A request first reaches a Windows machine and its HTTP listener. IIS uses a binding to decide which site should handle the request. The application pool and application then process it.

A binding identifies protocol, IP address, port, and optionally hostname. For HTTPS, a certificate and TLS/SNI settings also matter. Microsoft describes these fields in [IIS site bindings](https://learn.microsoft.com/en-us/iis/configuration/system.applicationHost/sites/site/bindings/binding).

## Follow a browser request

```text
browser -> DNS -> server IP -> route/firewall -> TCP 80 or 443
 -> IIS/HTTP.sys listener -> matching site binding -> app pool -> application
```

If a site listens on `10.0.4.20:8080:orders.internal`, then a request to another IP, port, or hostname may hit no matching site even when the Windows machine is reachable. A “default website works” test may not prove that the intended hostname binding works.

## Windows checks

Run these on the Windows server or client involved in the failure:

```powershell
Resolve-DnsName orders.internal
Test-NetConnection orders.internal -Port 443
Get-NetTCPConnection -State Listen
Get-NetRoute
```

`Test-NetConnection` checks a TCP path to a host and port; it does not validate the full HTTP site, certificate name, application pool, or authentication. Use `curl.exe -v https://orders.internal/` to inspect the HTTP/TLS request from Windows.

In IIS Manager, inspect **Bindings** for the exact protocol, IP, port, hostname, and certificate. Then check the Windows Defender Firewall rule, IIS logs, application-pool state, and application logs.

## Failure exercise

On a disposable Windows lab (not a production server), configure a simple site on port 8081. Make one request with the right IP/port but wrong Host header, then a request with the correct hostname. Observe how DNS, TCP reachability, and IIS site selection are separate.

Do not change production firewall or IIS bindings as a learning experiment. A local Windows Server VM or approved lab is suitable. On a Mac, real IIS requires a Windows environment; a Linux container is not IIS.

## Senior backend lens

- Reverse proxies and IIS can create multiple hops. Identify whether the error came from HTTP.sys/IIS, the application, or an upstream proxy.
- HTTPS can bind by IP/port and SNI hostname. A certificate mismatch can coexist with an open TCP port.
- Windows firewall, IIS bindings, and application-level authorization are separate controls.
- A server can listen on loopback only or a specific interface. Inspect the actual bind address instead of assuming “port open somewhere” means reachable externally.

## Checkpoint

If `Test-NetConnection server -Port 443` succeeds but the browser shows the wrong site, what IIS binding fields should you check? If the port test fails, has the HTTP application been tested yet?
