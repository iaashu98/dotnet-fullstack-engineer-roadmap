DOCKER_ECS_MASTERY_GUIDE.txt
FILE PART 3 OF 4

=========================================
PHASE 5 -- PREPARING IMAGE FOR PRODUCTION
=========================================


5.1 WHY WE DO NOT USE DOCKER-COMPOSE IN PRODUCTION
-----------------------------------------------------

Docker Compose runs on a single machine. It does not provide:
    - High availability (if the machine dies, everything dies)
    - Horizontal scaling across multiple machines
    - Automatic restarts with health-based checks
    - Rolling deployments
    - Load balancing across instances
    - Service discovery beyond a single Docker network
    - Secrets management (Compose env vars are plain text on disk)

Docker Compose is a development and testing tool. In production, you need an orchestrator:
    - AWS ECS (Elastic Container Service)
    - Kubernetes (EKS on AWS)
    - Azure Container Apps
    - Google Cloud Run

Think of it this way:

    LOCAL DEVELOPMENT:       docker-compose up  (single machine, manual)
    PRODUCTION:              ECS / Kubernetes    (multi-machine, automated, resilient)

The container IMAGES are the same. The orchestration layer changes entirely.


5.2 IMAGE TAGGING STRATEGY
----------------------------

Every image has a tag. When you build:

    docker build -t myapp:latest .

The tag "latest" is a convention, not a special keyword. It does NOT automatically point to the newest image. It is just a string that Docker uses as the default when no tag is specified.

PROBLEM WITH "LATEST" IN PRODUCTION:

    1. You deploy myapp:latest to ECS
    2. You build a new version, push myapp:latest to ECR
    3. ECS does NOT automatically pull the new image
    4. When ECS starts a new task, it pulls "latest" but may get the cached old version
    5. Different tasks might run different versions of "latest"
    6. You have NO way to know which version is running
    7. You cannot rollback because "latest" already points to the broken version

RECOMMENDED TAGGING STRATEGY:

    USE IMMUTABLE TAGS based on:

    Option 1: Git commit SHA
        myapp:a1b2c3d4

        Pros: Directly traceable to source code. Unique. Immutable.
        Cons: Not human-readable.

    Option 2: Semantic version + build number
        myapp:1.2.3-45

        Pros: Human-readable. Conveys meaning.
        Cons: Requires version management.

    Option 3: Git SHA + latest (belt and suspenders)
        Tag with SHA for deployments, also tag with latest for convenience:
        myapp:a1b2c3d4
        myapp:latest

        Deploy using the SHA tag. Use latest only for local development.

    IN CI/CD:
        IMAGE_TAG=$(git rev-parse --short HEAD)
        docker build -t myapp:$IMAGE_TAG .
        docker push $REGISTRY/myapp:$IMAGE_TAG
        # Update ECS task definition to use myapp:$IMAGE_TAG


5.3 LAYER OPTIMIZATION
------------------------

Earlier we discussed layer caching for build speed. For production images, we also care about image SIZE.

OPTIMIZATION TECHNIQUES:

    1. USE MULTI-STAGE BUILDS (already covered)
       Final image has only runtime + compiled output, not SDK.

    2. USE SMALLER BASE IMAGES
       aspnet:8.0-alpine (~110MB) instead of aspnet:8.0 (~220MB)

       Test your application on Alpine first. Some native dependencies
       compiled against glibc will not work on musl (Alpine's libc).

    3. DO NOT COPY UNNECESSARY FILES
       Create a .dockerignore file:

            bin/
            obj/
            .git/
            .vs/
            .vscode/
            *.md
            docker-compose*.yml
            .env
            tests/

       Without .dockerignore, the COPY . . instruction copies everything,
       including your .git directory (potentially hundreds of MB), test projects,
       documentation, and IDE configuration.

    4. COMBINE RUN COMMANDS
       Each RUN creates a layer. Minimize layers for runtime operations:

       INSTEAD OF:
            RUN apt-get update
            RUN apt-get install -y curl
            RUN rm -rf /var/lib/apt/lists/*

       DO:
            RUN apt-get update && \
                apt-get install -y --no-install-recommends curl && \
                rm -rf /var/lib/apt/lists/*

       This creates one layer instead of three, and the cleanup (rm) actually
       reduces the layer size. If rm is in a separate RUN, the files are already
       committed to a previous layer and the image size does not decrease.

    5. ORDER LAYERS BY CHANGE FREQUENCY
       Put things that change least at the top:
            Base image      (changes never)
            System packages (changes rarely)
            Project files   (changes when dependencies change)
            NuGet restore   (changes when dependencies change)
            Source code      (changes every build)
            Publish         (changes every build)


5.4 REDUCING ATTACK SURFACE
------------------------------

Every binary, library, and tool in your image is a potential vulnerability. The principle is: if it is not needed at runtime, it should not be in the image.

    INCLUDE:                        EXCLUDE:
    .NET ASP.NET runtime            .NET SDK
    Your compiled DLLs              Source code
    Runtime config files            Build tools
    (maybe) curl for health check   Git, SSH, editors

Production Dockerfile additions:

    # Remove shells if possible (use distroless or chiseled images)
    # .NET 8 provides "chiseled" images:
    FROM mcr.microsoft.com/dotnet/aspnet:8.0-noble-chiseled

    Chiseled images:
        - Based on Ubuntu "chiseled" (minimal, no package manager)
        - No shell (sh, bash)
        - No root user (non-root by default)
        - ~100MB for ASP.NET runtime
        - Cannot exec into the container for debugging

    TRADEOFF:
        Chiseled images are MORE SECURE but HARDER TO DEBUG.
        You cannot run "docker exec -it container bash" because there is no bash.
        Use them for production. Use standard images for development.


5.5 NON-ROOT USERS (EXPANDED)
-------------------------------

We covered this in Phase 2, but here is the production rationale:

    ATTACK SCENARIO WITHOUT NON-ROOT:
        1. Attacker finds a Remote Code Execution (RCE) vulnerability in your .NET app
        2. Attacker gains shell access inside the container
        3. Container is running as root
        4. Attacker can read /etc/shadow, install tools, modify system files
        5. If a container-escape vulnerability exists, attacker has root on the HOST

    ATTACK SCENARIO WITH NON-ROOT:
        1. Same RCE vulnerability
        2. Attacker gains shell access inside the container
        3. Container is running as "appuser" with minimal permissions
        4. Attacker cannot read /etc/shadow, cannot install system packages
        5. Even with container-escape, attacker has limited privileges on the host

    For .NET 8 images, use the built-in non-root user:
        USER app

    Or the chiseled images which are non-root by default.


5.6 SECRETS HANDLING
----------------------

NEVER put secrets in:
    - Dockerfile (they become part of the image layers and can be extracted)
    - docker-compose.yml committed to Git
    - Environment variables in ECS task definition JSON (visible in console)

WHERE SECRETS SHOULD LIVE:

    LOCAL DEVELOPMENT:
        .env file (listed in .gitignore, never committed)
        docker-compose reads .env automatically:

            # .env file
            POSTGRES_PASSWORD=localdevpassword
            JWT_SECRET=dev-secret-key

            # docker-compose.yml
            environment:
              POSTGRES_PASSWORD: ${POSTGRES_PASSWORD}

    PRODUCTION (AWS):
        AWS Secrets Manager or AWS Systems Manager Parameter Store

        In ECS task definition:
            "secrets": [
                {
                    "name": "ConnectionStrings__DefaultConnection",
                    "valueFrom": "arn:aws:secretsmanager:us-east-1:123456789:secret:myapp/db-conn-string"
                }
            ]

        ECS automatically fetches the secret value and injects it as an environment
        variable into the container. The secret never appears in the task definition.

        The task execution role must have permission to read the secret:
            secretsmanager:GetSecretValue for Secrets Manager
            ssm:GetParameters for Parameter Store

WHAT WOULD BREAK:

    If you hardcode secrets in your Dockerfile:
        ENV ConnectionStrings__DefaultConnection="Host=prod-db.rds.amazonaws.com;Password=REALPASSWORD"

    Anyone who pulls your image can run:
        docker history myimage --no-trunc

    And see every layer instruction, including your ENV with the plaintext password.
    Even if you delete the ENV in a later layer, it persists in the image history.


=========================================
PHASE 6 -- SHIPPING TO AWS ECS
=========================================


6.1 WHAT ECS REALLY IS INTERNALLY
------------------------------------

ECS is Amazon's container orchestration service. Think of it as the production version of docker-compose, but distributed across multiple machines.

    DOCKER COMPOSE (local):
        - Reads a YAML file
        - Runs containers on YOUR machine
        - You manage everything manually

    ECS (production):
        - Reads a Task Definition (JSON)
        - Runs containers on EC2 instances or Fargate
        - Amazon manages scheduling, placement, restarts, scaling

ECS has four main concepts that map roughly to Docker Compose concepts:

    DOCKER COMPOSE CONCEPT          ECS CONCEPT
    ---------------------------------------------------------------
    docker-compose.yml              Task Definition
    A group of services             A Task (running instance of Task Definition)
    services: section               Container Definitions inside Task Definition
    docker-compose up               ECS Service (keeps N tasks running)
    Docker machine                  ECS Cluster (group of compute resources)
    docker build + push             ECR (Elastic Container Registry)

MENTAL MODEL:

    +------- ECS CLUSTER --------+
    |                             |
    |  +--- ECS SERVICE ------+  |
    |  | Desired count: 3     |  |
    |  |                      |  |
    |  | Task 1 (running)     |  |
    |  |   Container A        |  |
    |  |   Container B        |  |
    |  |                      |  |
    |  | Task 2 (running)     |  |
    |  |   Container A        |  |
    |  |   Container B        |  |
    |  |                      |  |
    |  | Task 3 (running)     |  |
    |  |   Container A        |  |
    |  |   Container B        |  |
    |  +----------------------+  |
    |                             |
    +-----------------------------+


6.2 WHAT IS A TASK DEFINITION
-------------------------------

A Task Definition is a JSON document that describes:
    - Which container images to run
    - How much CPU and memory each container gets
    - What ports to expose
    - What environment variables and secrets to inject
    - What IAM role the containers assume
    - Where to send logs
    - Health check configuration

Think of it as the Dockerfile + docker-compose.yml merged into a single deployment specification.

    {
        "family": "rewards-service",
        "networkMode": "awsvpc",
        "requiresCompatibilities": ["FARGATE"],
        "cpu": "256",
        "memory": "512",
        "executionRoleArn": "arn:aws:iam::role/ecsTaskExecutionRole",
        "taskRoleArn": "arn:aws:iam::role/rewardsServiceTaskRole",
        "containerDefinitions": [
            {
                "name": "rewards-api",
                "image": "123456789.dkr.ecr.us-east-1.amazonaws.com/rewards-service:a1b2c3d",
                "portMappings": [
                    {
                        "containerPort": 8080,
                        "protocol": "tcp"
                    }
                ],
                "environment": [
                    {
                        "name": "ASPNETCORE_ENVIRONMENT",
                        "value": "Production"
                    }
                ],
                "secrets": [
                    {
                        "name": "ConnectionStrings__DefaultConnection",
                        "valueFrom": "arn:aws:secretsmanager:us-east-1:123456789:secret:prod/rewards/db-conn"
                    }
                ],
                "logConfiguration": {
                    "logDriver": "awslogs",
                    "options": {
                        "awslogs-group": "/ecs/rewards-service",
                        "awslogs-region": "us-east-1",
                        "awslogs-stream-prefix": "ecs"
                    }
                },
                "healthCheck": {
                    "command": ["CMD-SHELL", "wget --no-verbose --tries=1 --spider http://localhost:8080/health || exit 1"],
                    "interval": 30,
                    "timeout": 5,
                    "retries": 3,
                    "startPeriod": 60
                }
            }
        ]
    }

KEY FIELDS EXPLAINED:

    family:                   Name for this task definition. Like a project name.
    networkMode: "awsvpc":    Each task gets its own ENI (elastic network interface) and IP.
    cpu/memory:               Fargate resource allocation (in CPU units and MB).
                              256 CPU units = 0.25 vCPU. 512 MB = 0.5 GB RAM.
    executionRoleArn:         IAM role ECS uses to pull images from ECR, fetch secrets.
    taskRoleArn:              IAM role YOUR APPLICATION uses to call AWS services (S3, SQS, etc.).
    containerDefinitions:     Array of containers (like services in docker-compose).


6.3 WHAT IS AN ECS SERVICE
----------------------------

An ECS Service ensures that N copies of your Task Definition are always running. If a task crashes, the service automatically starts a replacement.

    ECS Service Configuration:
        Task Definition:  rewards-service:5 (revision 5)
        Desired count:    3
        Launch type:      FARGATE
        Load balancer:    ALB target group
        Auto-scaling:     Min 2, Max 10, target CPU 70%

    WHAT THE SERVICE DOES:
        1. Launches 3 tasks (3 running containers)
        2. Registers each task with the ALB target group
        3. Monitors task health via health checks
        4. If a task crashes, starts a replacement
        5. If you update the task definition, performs a rolling deployment
        6. If CPU exceeds 70%, scales up to more tasks (up to 10)
        7. If CPU drops below threshold, scales down (to minimum 2)


6.4 EC2 LAUNCH TYPE VS FARGATE
---------------------------------

    EC2 LAUNCH TYPE:
        You provision and manage EC2 instances.
        You install the ECS agent on them.
        You choose instance types, manage OS patches, handle capacity.
        Containers run directly on these EC2 instances.
        You pay for the EC2 instances whether containers use them fully or not.

        Cost structure: Pay for EC2 instances (always on)
        Responsibility: You manage the instances
        Best for: Predictable workloads, GPU needs, cost optimization at scale

    FARGATE LAUNCH TYPE:
        You specify CPU and memory for each task.
        AWS provisions the compute automatically.
        You have NO access to the underlying infrastructure.
        No EC2 instances to manage, patch, or scale.

        Cost structure: Pay per task per second (CPU + memory)
        Responsibility: AWS manages infrastructure
        Best for: Variable workloads, small teams, reducing operational overhead

    PRACTICAL COMPARISON:

        ASPECT              EC2 LAUNCH TYPE          FARGATE
        -----------------------------------------------------------------
        Infrastructure      You manage EC2           AWS manages infra
        Pricing             Per EC2 instance/hr      Per task vCPU/GB/sec
        Startup time        Fast (container pull)    15-45 sec (provision + pull)
        Max task size       Limited by instance      16 vCPU, 120 GB RAM
        SSH access          Yes (to EC2 host)        No
        GPU support         Yes                      No (as of now)
        Persistent storage  EBS on host              EFS only
        Cost at scale       Cheaper (if optimized)   More expensive
        Ops overhead        Higher                   Near zero

    MENTAL MODEL:
        EC2 = "I rent apartments and decide how to assign rooms"
        Fargate = "I book hotel rooms on demand, hotel manages the building"


6.5 HOW NETWORKING DIFFERS BETWEEN EC2 AND FARGATE
-----------------------------------------------------

    EC2 LAUNCH TYPE with "bridge" network mode:
        Multiple containers share the EC2 instance's network stack.
        Port mapping works like docker run -p:
            Host port 8081 -> Container port 8080 (rewards-service)
            Host port 8082 -> Container port 8080 (points-service)

        If two tasks of the same service need port 8081, they cannot run on the same EC2 instance.
        This is the "port exhaustion" problem.

    EC2 LAUNCH TYPE with "awsvpc" network mode:
        Each task gets its own ENI (elastic network interface) and its own private IP.
        No port conflicts because each task has its own IP.
        But EC2 instances have a limit on the number of ENIs they can support.

    FARGATE (always uses "awsvpc"):
        Every task gets its own ENI and IP.
        No port conflicts ever.
        No host to worry about.
        Tasks communicate via VPC networking.

    HOW TRAFFIC FLOWS:

        FARGATE:
            Internet
                |
            Application Load Balancer (ALB)
                |
            Target Group (list of task IPs)
                |
            +-------+   +-------+   +-------+
            |Task 1 |   |Task 2 |   |Task 3 |
            |IP: x.1|   |IP: x.2|   |IP: x.3|
            |:8080  |   |:8080  |   |:8080  |
            +-------+   +-------+   +-------+

        Each task has its own private IP in your VPC subnet.
        The ALB distributes traffic across all healthy task IPs.
        All three tasks use port 8080 -- no conflict because different IPs.


6.6 HOW CONTAINER PORT MAPPING WORKS IN ECS
----------------------------------------------

IN DOCKER (local):
    -p 8081:8080 maps host:8081 to container:8080

IN ECS (Fargate, awsvpc mode):
    There is no host port mapping. Each task has its own IP and the container port IS the accessible port.
    portMappings just declares which port to expose:

        "portMappings": [{"containerPort": 8080, "protocol": "tcp"}]

    The ALB target group knows to send traffic to port 8080 on each task's IP.

IN ECS (EC2, bridge mode):
    Host port mapping works similarly to Docker:
        "portMappings": [{"containerPort": 8080, "hostPort": 8081}]

    Or use dynamic port mapping (hostPort: 0):
        "portMappings": [{"containerPort": 8080, "hostPort": 0}]

    Docker assigns a random available port on the host.
    The ALB uses dynamic port discovery to route traffic to the correct port.
    This solves the port exhaustion problem on EC2.


6.7 HOW ENVIRONMENT VARIABLES ARE INJECTED
---------------------------------------------

ECS supports two methods:

    PLAIN ENVIRONMENT VARIABLES:
        Defined directly in the task definition.
        Visible in the ECS console and API.
        Use for non-sensitive configuration:

            "environment": [
                {"name": "ASPNETCORE_ENVIRONMENT", "value": "Production"},
                {"name": "ASPNETCORE_HTTP_PORTS", "value": "8080"}
            ]

    SECRETS (from AWS Secrets Manager or SSM Parameter Store):
        Referenced by ARN in the task definition.
        ECS fetches the value at task startup and injects as an environment variable.
        The secret value never appears in the task definition.
        The execution role must have permission to fetch the secret.

            "secrets": [
                {
                    "name": "ConnectionStrings__DefaultConnection",
                    "valueFrom": "arn:aws:secretsmanager:us-east-1:123456789:secret:prod/db-conn"
                }
            ]

    WHAT HAPPENS INTERNALLY:
        1. ECS starts a new task
        2. The ECS agent (or Fargate platform) reads the task definition
        3. For plain env vars, it passes them directly to the container
        4. For secrets, it calls Secrets Manager / SSM API using the execution role
        5. It receives the secret value
        6. It passes the value as a regular environment variable to the container
        7. Your .NET app reads it via Configuration["ConnectionStrings:DefaultConnection"]


6.8 HOW LOGGING WORKS IN ECS
-------------------------------

Containers write logs to stdout and stderr. Docker captures these streams.

In ECS, you configure a log driver in the task definition:

    "logConfiguration": {
        "logDriver": "awslogs",
        "options": {
            "awslogs-group": "/ecs/rewards-service",
            "awslogs-region": "us-east-1",
            "awslogs-stream-prefix": "ecs"
        }
    }

This sends all stdout/stderr output from the container to CloudWatch Logs.

    LOG STREAM NAME FORMAT:
        ecs/{container-name}/{task-id}
        Example: ecs/rewards-api/a1b2c3d4-5678-90ab-cdef-ghijklmnopqr

FOR .NET APPLICATIONS:

    Configure your app to write structured logs to the console (stdout):

        builder.Logging.AddConsole();
        builder.Logging.AddJsonConsole();  // Structured JSON for CloudWatch

    In appsettings.Production.json:
        "Logging": {
            "LogLevel": {
                "Default": "Information",
                "Microsoft.AspNetCore": "Warning"
            },
            "Console": {
                "FormatterName": "json"
            }
        }

    JSON-formatted logs in CloudWatch allow you to use CloudWatch Insights to query:
        fields @timestamp, @message
        | filter Level = "Error"
        | sort @timestamp desc
        | limit 50

WHAT WOULD BREAK:

    If your .NET app writes logs to a file (like /var/log/myapp.log) instead of stdout:
        - The log file is inside the container's ephemeral filesystem
        - When the container dies, the logs are GONE
        - CloudWatch never sees the logs because the awslogs driver captures stdout only
        - You cannot debug production issues

    RULE: Always log to stdout/stderr in containers. Let the orchestrator handle log routing.


6.9 HOW SCALING WORKS IN ECS
-------------------------------

ECS supports two types of scaling:

    SERVICE AUTO SCALING (application level):
        Adjusts the number of running tasks based on metrics.

        Scaling policies:
            Target tracking: "Keep average CPU at 70%"
                If CPU > 70%, launch more tasks.
                If CPU < 70%, terminate excess tasks.

            Step scaling: "If CPU > 80% for 5 minutes, add 2 tasks"
                More granular control.

            Scheduled: "Scale to 10 tasks at 9 AM, back to 3 at 6 PM"
                For predictable traffic patterns.

        Configuration:
            Minimum tasks: 2 (never go below this, for high availability)
            Maximum tasks: 20 (cost protection)
            Desired tasks: 3 (starting point)

    CLUSTER AUTO SCALING (infrastructure level, EC2 only):
        Adjusts the number of EC2 instances based on demand.
        If services need more tasks but no EC2 capacity, add instances.
        Uses EC2 Auto Scaling Groups.

        NOT APPLICABLE TO FARGATE -- AWS manages the infrastructure.

    SCALING FLOW (Fargate):

        1. CloudWatch alarm: CPU > 70% for 3 minutes
        2. Auto Scaling policy triggers: add 2 tasks
        3. ECS creates 2 new tasks from the task definition
        4. Fargate provisions compute (ENI, CPU, memory)
        5. Container image is pulled from ECR
        6. Container starts, runs health check
        7. Once healthy, ALB adds the new tasks to the target group
        8. Traffic is distributed across all healthy tasks
        9. Time elapsed: approximately 45-90 seconds


THINKING EXERCISE -- PHASE 6:

    1. You have a task definition with 256 CPU units and 512 MB memory. Your .NET app
       normally uses 300 MB. Under load, it spikes to 600 MB. What happens?

    2. Your ECS service has a desired count of 3. You push a new task definition
       (new image tag). How does ECS update the running tasks without downtime?

    3. You forgot to grant secretsmanager:GetSecretValue to the execution role.
       What error do you see when the task starts?

    4. Your containers run on Fargate. You need to SSH into one to debug. Can you?
       If not, what alternatives do you have?


END OF PART 3
--------------
Continues in Part 4 with Phase 7 (Local to Cloud Mental Model), Phase 8 (Advanced Understanding), 
Summary Checklist, Self-Evaluation Test, and 7-Day Hands-On Roadmap.
