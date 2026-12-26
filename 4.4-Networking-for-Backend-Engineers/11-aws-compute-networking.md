# 11 — EC2, ECS, and Lambda networking

## Mental model: compute products attach your code to a network differently

The code may be similar, but the network identity and connection path differ by compute model. Ask what has an IP/interface, where the process listens, which subnet/route applies, and what security group controls the flow.

## EC2

An EC2 instance is a virtual machine with one or more Elastic Network Interfaces (ENIs), private IP addresses, and optionally public addressing. The instance operating system adds its own listener and host firewall. A security group controls interface-level traffic; routes come from the subnet route table.

For an EC2-hosted API to reach RDS, check the instance's name resolution, route, security-group egress, RDS security-group ingress, host/application behavior, and return path.

## ECS

ECS places containers into tasks. With `awsvpc` mode, each task gets an ENI and private IP, and a security group can be associated with the task. This makes task-level traffic policy possible. AWS recommends `awsvpc` for cases needing task network isolation and security groups; see [ECS network security guidance](https://docs.aws.amazon.com/AmazonECS/latest/developerguide/security-network.html).

An Application Load Balancer normally reaches service targets on the configured task port. Trace two connections: client-to-ALB and ALB-to-task. Check the ALB's security group, task security group, target registration/health, listener/target port, and task subnet routes.

Do not assume that “container port,” “host port,” and “load balancer listener port” are the same number. Write down each side of each connection.

## Lambda

Lambda functions are not ordinary long-running VMs that you log into. When attached to a VPC, Lambda connects to private VPC resources through managed network interfaces. A VPC-connected function's outbound path is governed by that VPC configuration and routes.

Attaching a Lambda function to a public subnet does not itself give it a public IP or internet access. Internet access requires a configured egress path, commonly a NAT Gateway for IPv4. Some AWS service access can use VPC endpoints instead. See [Lambda VPC configuration](https://docs.aws.amazon.com/lambda/latest/dg/configuration-vpc.html).

Use VPC attachment when the function needs private VPC resources, not as a generic way to “make Lambda secure.” It adds network design and operational constraints.

## Compare the caller identity

| Workload | Network identity to inspect | Common mistake |
| --- | --- | --- |
| EC2 process | Instance ENI/IP plus OS listener/firewall | Opening SG but forgetting OS firewall or service bind address |
| ECS `awsvpc` task | Task ENI/IP and task security group | Allowing traffic to instance/ALB but not to task port |
| Lambda in VPC | Subnet/managed ENI path and function security group | Assuming public subnet placement gives internet access |

## Troubleshooting exercise

For an ECS API that cannot reach RDS, write a flow worksheet:

```text
caller: task ENI + task security group
destination: RDS DNS name -> private IP + DB security group
protocol/port: TCP 5432
route: local VPC route in both subnets
policy: app SG egress / DB SG ingress / NACLs
listener: RDS endpoint available
application: TLS/auth/database name
```

Then mark each item observed, assumed, or unknown. This prevents a console tour from replacing evidence.

## Senior backend lens

- ECS task count consumes subnet addresses; a healthy service can fail to scale if the subnet runs out of IPs.
- A target group can be unhealthy because of wrong health-check path, port, security group, or app readiness—not only because a task crashed.
- Lambda networking can create connection pressure against databases. Use an appropriate connection strategy and understand concurrency.
- Security-group and route behavior is observable through flow logs, reachability tools, and service-side logs; no single view tells the whole story.

## Checkpoint

Why does a client-to-ALB success not prove ALB-to-task success? What changes in the network identity when ECS uses `awsvpc`? Why does Lambda in a public subnet not automatically get internet access?
