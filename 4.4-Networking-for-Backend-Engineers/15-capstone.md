# 15 — Capstone: diagnose a service outage

## Scenario

A .NET API in an ECS service cannot read from PostgreSQL. The incident report says, “Database networking is broken.” Your job is to replace that phrase with evidence and a concrete failing layer.

Architecture:

```text
client -> ALB -> ECS task -> RDS PostgreSQL
                     |
                     +-> RabbitMQ broker
```

## Step 1: write the flows

| Caller | Destination | Protocol/port | Question |
| --- | --- | --- | --- |
| client | ALB DNS | TCP/TLS 443 | Does public DNS and TLS work? |
| ALB | task ENI | TCP app port | Is target healthy and task SG allowing ALB SG? |
| task | RDS endpoint | TCP 5432 | Does task-side DNS, route, policy, listener, and auth work? |
| task | RabbitMQ endpoint | TCP 5672 (if AMQP) | Is broker client traffic allowed and protocol login working? |

Each row is a separate connection. Do not debug the ALB-to-task flow when the task-to-RDS flow is the one failing.

## Step 2: gather evidence in order

For the failing task, record:

1. Effective DB hostname and port from runtime configuration.
2. DNS answer from the task's network environment.
3. Task ENI/subnet and route table.
4. Task security-group egress and DB security-group ingress.
5. NACL rules in both subnets, including reply ports.
6. Flow log or reachability evidence.
7. TCP listener/endpoint state and RDS availability.
8. TLS mode, database name, credentials, and application logs.
9. Return route and whether existing pooled sockets are stale.

Label each item **observed**, **assumed**, or **unknown**. Turn every assumption into a check.

## Step 3: choose the right next check

### Failure A: unknown host

Start with task-side DNS, resolver configuration, endpoint spelling, and VPC DNS settings. A security group cannot fix a name that does not resolve.

### Failure B: DNS returns an RDS private IP, TCP times out

Inspect routes, SG rules, NACLs, and flow logs. Look for dropped request/reply traffic and subnet association mistakes. Also confirm the source address actually belongs to the expected task ENI/security group.

### Failure C: TCP is refused

Check endpoint/port and database availability/listener. Confirm the client is not using the host-mapped Docker port or an old/stale address.

### Failure D: TCP works, password fails

Stop changing routes. Check runtime secret value, username, database, authentication mode, and grants. Network reachability has been established to the database protocol layer.

### Failure E: API-to-RDS works, but API-to-RabbitMQ fails

Treat it as a distinct flow. Check broker DNS, AMQP port, TLS requirements, broker SG, username/vhost/permissions, and queue/exchange configuration. A healthy database path says nothing about this connection.

## Step 4: translate the same reasoning to the local lab

The Docker lab gives you three safe failures:

- wrong hostname: DNS fails;
- stopped database: name may resolve, but TCP cannot reach a listener;
- wrong password: DNS and TCP succeed, authentication fails.

Run `/diag` for each case and compare the fields. Then inspect API and database logs. This is the same method as the AWS scenario, with Docker DNS and a local virtual network instead of VPC resources.

## Final exercise

Without looking at the answer patterns above, write a one-page incident note containing:

- the caller and destination;
- exact hostname, resolved IP, protocol, and port;
- the first failing layer and evidence;
- the smallest corrective change;
- a validation from the original caller;
- how to prevent recurrence (monitoring, config validation, route/policy ownership, or runbook update).

## Completion standard

You are ready to move from fundamentals into independent troubleshooting when you can:

- distinguish DNS, route, policy, listener, TLS, and application failures;
- explain why a response path is required;
- account for Docker, proxy, load balancer, and cloud network boundaries;
- name the correct source environment for each diagnostic command;
- avoid changing unrelated layers just because the symptom says “timeout.”
