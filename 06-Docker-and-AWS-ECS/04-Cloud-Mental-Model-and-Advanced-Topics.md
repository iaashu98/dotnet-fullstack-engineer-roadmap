DOCKER_ECS_MASTERY_GUIDE.txt
FILE PART 4 OF 4

=========================================
PHASE 7 -- FROM LOCAL TO CLOUD MENTAL MODEL
=========================================


7.1 MAPPING DOCKER COMPOSE CONCEPTS TO ECS CONCEPTS
------------------------------------------------------

This is the bridge between local development and production. Every concept you learned with Docker Compose has a direct counterpart in ECS.

    DOCKER COMPOSE                  AWS ECS
    -----------------------------------------------------------------------
    docker-compose.yml              Task Definition (JSON)
    service (e.g., api:)            Container Definition inside Task Def
    docker-compose up               ECS Service (desired count = N)
    Container                       Task (running instance of Task Def)
    Docker network                  VPC + Security Groups + awsvpc mode
    Service name DNS                AWS Cloud Map (service discovery) or ALB
    ports: "8080:8080"              portMappings + ALB listener rules
    depends_on                      No equivalent (use retry logic in app)
    volumes: pgdata:...             EFS (Elastic File System) or EBS
    environment: KEY=VALUE          environment in container definition
    .env file (secrets)             AWS Secrets Manager / SSM Parameter Store
    docker build                    CodeBuild / GitHub Actions + docker build
    docker push                     Push to ECR (Elastic Container Registry)
    docker-compose up --scale=3     ECS Service desired count = 3
    healthcheck:                    healthCheck in container definition + ALB health check
    docker logs                     CloudWatch Logs (awslogs driver)
    docker-compose down             Delete ECS Service
    docker network create           VPC Subnets + Security Groups
    localhost (within container)     Same (localhost still means self)
    Service name (cross-service)    ALB DNS name or Cloud Map service name

    VISUAL MAPPING:

    LOCAL (Docker Compose)              PRODUCTION (ECS + ALB + RDS)
    +---------------------------+       +---------------------------------------+
    |  docker-compose.yml       |       |  Task Definition                      |
    |                           |       |                                       |
    |  services:                |       |  containerDefinitions:                |
    |    api:                   |  -->  |    - name: api                        |
    |      build: ./Api         |       |      image: ECR/api:sha123            |
    |      ports: "8080:8080"   |       |      portMappings: [{8080}]           |
    |      environment:         |       |      environment: [...]               |
    |        DB=Host=db;...     |       |      secrets: [{valueFrom: SM ARN}]   |
    |      depends_on: [db]     |       |      (no equivalent -- use retries)   |
    |                           |       |                                       |
    |    db:                    |  -->  |  AWS RDS PostgreSQL Instance          |
    |      image: postgres:16   |       |  (managed, not a container)           |
    |      volumes: [pgdata]    |       |  (automatic backups, HA, patching)    |
    +---------------------------+       +---------------------------------------+


7.2 WHAT CHANGES WHEN MOVING FROM LOCAL POSTGRESQL TO RDS
-----------------------------------------------------------

In local development, PostgreSQL runs as a Docker container. In production, you use AWS RDS.

    WHAT CHANGES:

    CONNECTION STRING:
        Local:      Host=db;Port=5432;Database=mydb;Username=admin;Password=localpass
        Production: Host=mydb.abc123.us-east-1.rds.amazonaws.com;Port=5432;Database=mydb;Username=admin;Password=<from-secrets-manager>

    NETWORKING:
        Local:      API container connects to DB container via Docker network DNS
        Production: ECS task connects to RDS via VPC private subnet
                    RDS endpoint resolves to a private IP within your VPC
                    Security group on RDS must allow inbound on port 5432 from the ECS task's security group

    DATA PERSISTENCE:
        Local:      Docker named volume (fragile, local only)
        Production: RDS manages storage on EBS, with automated backups, point-in-time recovery

    MANAGEMENT:
        Local:      You manage everything (init scripts, upgrades, backups)
        Production: AWS handles patches, backups, failover, replication

    WHAT YOU REMOVE FROM PRODUCTION:
        - The db service from docker-compose (no PostgreSQL container in production)
        - Volume definitions for database data
        - Database init scripts (use RDS migrations or Flyway/DbUp/EF Migrations)

    WHAT STAYS THE SAME:
        - Your .NET application code (connection string is injected via environment)
        - Your Dockerfile
        - The container image
        - Health check logic

    NETWORKING (VISUAL):

        LOCAL:
            API Container ---(Docker Network)---> PostgreSQL Container
            172.18.0.2                              172.18.0.3

        PRODUCTION:
            ECS Task ---(VPC Private Subnet)---> RDS Instance
            10.0.1.50                             10.0.2.100
                                                  mydb.abc123.rds.amazonaws.com


7.3 WHAT BREAKS IF MISCONFIGURED
-----------------------------------

    MISTAKE 1: RDS security group does not allow traffic from ECS
        SYMPTOM: "Connection timed out" in your .NET app
        CAUSE: RDS security group inbound rules do not include the ECS task's security group
        FIX: Add inbound rule: TCP 5432 from ECS task security group

    MISTAKE 2: ECS task is in a public subnet, RDS is in a private subnet with no route
        SYMPTOM: Cannot resolve RDS hostname
        CAUSE: Subnets are not routable to each other
        FIX: Put ECS tasks in the same VPC. Use private subnets with proper route tables.

    MISTAKE 3: Connection string still says Host=db
        SYMPTOM: DNS resolution failure ("could not resolve hostname db")
        CAUSE: "db" was the Docker Compose service name. It does not exist in AWS.
        FIX: Use the RDS endpoint hostname

    MISTAKE 4: Hardcoded connection string in appsettings.json
        SYMPTOM: Works in dev, connects to wrong database in prod
        CAUSE: Environment variable override not set correctly in ECS task definition
        FIX: Verify the environment/secrets section in the task definition

    MISTAKE 5: No retry logic in .NET app
        SYMPTOM: Intermittent "connection refused" on deployment or scaling
        CAUSE: RDS failover, DNS propagation delay, or ECS task starting before network is ready
        FIX: Use EnableRetryOnFailure in Npgsql options

    MISTAKE 6: ECS task pulls "latest" tag but ECR still has old image
        SYMPTOM: Deployed "new version" but behavior is unchanged
        CAUSE: Image tag "latest" is cached. ECS did not pull the new image.
        FIX: Use immutable tags (commit SHA). Force new deployment with new tag.


7.4 COMMON PRODUCTION MISTAKES
---------------------------------

    1. RUNNING AS ROOT IN CONTAINER
       Risk: Any container-escape vulnerability gives attacker root on host
       Fix: USER app (or use chiseled images)

    2. NO HEALTH CHECKS
       Risk: ECS keeps sending traffic to crashed container
       Fix: Container-level healthCheck + ALB target group health check

    3. NO RESOURCE LIMITS
       Risk: Memory leak in .NET app causes OOM (out of memory), kills OTHER containers
       Fix: Set memory limits in task definition. Use .NET's GC container awareness:
            DOTNET_GCHeapHardLimit environment variable

    4. LOGGING TO FILES INSTEAD OF STDOUT
       Risk: Logs are lost when container dies. No CloudWatch visibility.
       Fix: Log to console only in containers

    5. STORING STATE IN CONTAINER FILESYSTEM
       Risk: State lost on restart. No horizontal scaling (each instance has different state).
       Fix: Use RDS, ElastiCache (Redis), S3, or DynamoDB for state

    6. NOT USING A .dockerignore FILE
       Risk: Image contains .git, test projects, documentation. 900MB+ images.
       Fix: Comprehensive .dockerignore file

    7. SINGLE CONTAINER, NO REDUNDANCY
       Risk: Container crash = downtime
       Fix: ECS Service with desired count >= 2, spread across multiple AZs


=========================================
PHASE 8 -- ADVANCED UNDERSTANDING
=========================================


8.1 CONTAINER LIFECYCLE
-------------------------

A container goes through these states:

    CREATED  -->  RUNNING  -->  STOPPED (exit code 0: success, non-zero: error)
        |
        +--> OOM KILLED (out of memory)

    CREATED:
        The container filesystem is prepared from the image layers.
        Network namespace is created. IP is assigned.
        But no processes are running yet.

    RUNNING:
        ENTRYPOINT process starts as PID 1 inside the container.
        For .NET: "dotnet MyService.dll" becomes the main process.
        Container stays in RUNNING state as long as PID 1 is alive.

    STOPPED:
        PID 1 exits. Container stops.
        Exit code 0 = clean shutdown. Exit code 137 = killed (SIGKILL/OOM).
        Exit code 143 = SIGTERM received and process exited voluntarily.

    IMPORTANT: If PID 1 crashes, the ENTIRE container stops. There is no supervisor
    restarting your process inside the container. The ORCHESTRATOR (ECS) is responsible
    for restarting the container by creating a new task.


8.2 SIGTERM HANDLING IN ASP.NET CORE
---------------------------------------

When ECS wants to stop your container (during scaling down, rolling deployment, or task replacement), it sends SIGTERM to PID 1.

    ECS SHUTDOWN SEQUENCE:

        1. ECS decides to stop the task (e.g., rolling deployment)
        2. ALB deregisters the task from the target group (stop new traffic)
        3. ALB waits for deregistration delay (default 300 seconds) to drain existing connections
        4. ECS sends SIGTERM to PID 1 in the container
        5. Your app has stopTimeout seconds (default 30) to shut down gracefully
        6. If still running after stopTimeout, ECS sends SIGKILL (forceful kill)

    WHAT YOUR .NET APP SHOULD DO ON SIGTERM:

        1. Stop accepting new HTTP requests
        2. Finish processing in-flight requests
        3. Close database connections cleanly
        4. Flush any buffered logs
        5. Exit with code 0

    ASP.NET Core handles this automatically via IHostApplicationLifetime:

        app.Lifetime.ApplicationStopping.Register(() =>
        {
            // Called when SIGTERM received
            // Finish in-flight work, close connections
            Log.Information("Shutting down gracefully...");
        });

        app.Lifetime.ApplicationStopped.Register(() =>
        {
            // Called after all shutdown is complete
            Log.Information("Shutdown complete.");
            Log.CloseAndFlush();  // if using Serilog
        });

    WHY THE EXEC FORM OF ENTRYPOINT MATTERS HERE:

        ENTRYPOINT ["dotnet", "MyService.dll"]   --> dotnet is PID 1, receives SIGTERM DIRECTLY
        ENTRYPOINT dotnet MyService.dll           --> /bin/sh is PID 1, may NOT forward SIGTERM

        If shell form is used, /bin/sh becomes PID 1 and receives the SIGTERM. Many shell
        implementations do not forward signals to child processes. Your .NET app never gets
        the signal, never shuts down gracefully, and gets SIGKILL after 30 seconds.

        RESULT: In-flight requests are dropped. Database transactions are left open.
        Users get 502 errors from the ALB.


8.3 GRACEFUL SHUTDOWN BEST PRACTICES
---------------------------------------

    1. ALWAYS USE EXEC FORM IN DOCKERFILE
       ENTRYPOINT ["dotnet", "MyService.dll"]

    2. CONFIGURE SHUTDOWN TIMEOUT IN .NET
       builder.WebHost.UseShutdownTimeout(TimeSpan.FromSeconds(20));
       Keep this LESS than ECS stopTimeout (default 30s) to ensure
       clean exit before SIGKILL.

    3. CONFIGURE ALB DEREGISTRATION DELAY
       Set the target group deregistration delay to match your shutdown needs.
       Default is 300 seconds -- too long for most APIs.
       Set to 30-60 seconds for typical REST APIs.

    4. USE CANCELLATION TOKENS IN CONTROLLERS
       public async Task<IActionResult> Get(CancellationToken ct)
       {
           var data = await _dbContext.Items.ToListAsync(ct);
           return Ok(data);
       }

       The CancellationToken is cancelled when the app is shutting down.
       Long-running operations should check it and abort promptly.

    5. BACKGROUND SERVICES MUST HANDLE CANCELLATION
       protected override async Task ExecuteAsync(CancellationToken stoppingToken)
       {
           while (!stoppingToken.IsCancellationRequested)
           {
               await ProcessQueueAsync(stoppingToken);
               await Task.Delay(1000, stoppingToken);
           }
       }


8.4 ROLLING DEPLOYMENTS
--------------------------

When you update a task definition with a new image tag, ECS performs a rolling deployment:

    CURRENT STATE: 3 tasks running v1
        [Task 1: v1]  [Task 2: v1]  [Task 3: v1]

    STEP 1: Start new task with v2
        [Task 1: v1]  [Task 2: v1]  [Task 3: v1]  [Task 4: v2 STARTING]

    STEP 2: v2 task passes health check, registered with ALB
        [Task 1: v1]  [Task 2: v1]  [Task 3: v1]  [Task 4: v2 HEALTHY]

    STEP 3: Drain and stop one v1 task
        [Task 1: DRAINING]  [Task 2: v1]  [Task 3: v1]  [Task 4: v2]

    STEP 4: Start another v2 task
        [Task 2: v1]  [Task 3: v1]  [Task 4: v2]  [Task 5: v2 STARTING]

    ... continues until all tasks are v2 ...

    FINAL STATE:
        [Task 4: v2]  [Task 5: v2]  [Task 6: v2]

    CONFIGURATION OPTIONS:

        minimumHealthyPercent: 100    --> always keep at least 100% of desired count running
                                          (means old tasks stay until new ones are healthy)
        maximumPercent: 200           --> can temporarily run up to 200% of desired count
                                          (allows running both old and new simultaneously)

    WITH desired count = 3, min = 100%, max = 200%:
        - Always at least 3 tasks running (100% of 3)
        - Temporarily up to 6 tasks running (200% of 3)
        - Zero downtime: old tasks serve traffic until new tasks are proven healthy

    IF ROLLBACK NEEDED:
        Update the service to use the previous task definition revision.
        ECS performs another rolling deployment back to the old version.
        This is why immutable image tags matter -- you can always specify the exact
        previous version.


8.5 IMAGE REGISTRY -- ECR DEEP EXPLANATION
---------------------------------------------

Amazon Elastic Container Registry (ECR) is a private Docker image registry. It is where your production images live.

    WORKFLOW:

        1. Build image locally or in CI/CD
           docker build -t rewards-service:abc123 .

        2. Tag for ECR
           docker tag rewards-service:abc123 123456789.dkr.ecr.us-east-1.amazonaws.com/rewards-service:abc123

        3. Authenticate Docker to ECR
           aws ecr get-login-password --region us-east-1 | docker login --username AWS --password-stdin 123456789.dkr.ecr.us-east-1.amazonaws.com

        4. Push to ECR
           docker push 123456789.dkr.ecr.us-east-1.amazonaws.com/rewards-service:abc123

        5. ECS pulls from ECR when starting tasks

    ECR FEATURES:

        Image scanning:         Automated vulnerability scanning on push
        Lifecycle policies:     Auto-delete images older than N days or keep only last N images
        Replication:            Cross-region or cross-account image replication
        Immutability:           Enable image tag immutability to prevent overwriting tags
        Encryption:             Images encrypted at rest using KMS

    ECR LIFECYCLE POLICY EXAMPLE:

        Keep only the last 30 images. Delete the rest to save storage costs.
        {
            "rules": [
                {
                    "rulePriority": 1,
                    "description": "Keep last 30 images",
                    "selection": {
                        "tagStatus": "any",
                        "countType": "imageCountMoreThan",
                        "countNumber": 30
                    },
                    "action": {
                        "type": "expire"
                    }
                }
            ]
        }


8.6 CI/CD HIGH-LEVEL FLOW
-----------------------------

A complete CI/CD pipeline for .NET microservices on ECS:

    DEVELOPER WORKFLOW:

        1. Developer pushes code to Git (GitHub, CodeCommit)
        2. CI pipeline triggers (GitHub Actions, CodePipeline, Jenkins)

    CI (Continuous Integration):

        3. Pipeline checks out code
        4. Runs dotnet restore
        5. Runs dotnet build
        6. Runs dotnet test (unit tests, integration tests)
        7. If tests pass, runs docker build
        8. Tags image with git commit SHA
        9. Pushes image to ECR
        10. (Optional) Runs security scan on ECR image

    CD (Continuous Deployment):

        11. Pipeline creates new ECS task definition revision with new image tag
        12. Updates ECS service to use new task definition
        13. ECS performs rolling deployment
        14. Pipeline monitors deployment (waits for service stability)
        15. If deployment fails (health checks fail), ECS rolls back automatically
            or pipeline triggers manual rollback

    PIPELINE VISUALIZATION:

        [Git Push]
            |
        [Build + Test] -- fail --> [Notify developer, stop]
            |
        [Docker Build + Push to ECR]
            |
        [Update ECS Task Definition]
            |
        [ECS Rolling Deployment]
            |
        [Health Check Monitoring]
            |
        [LIVE] -- or -- [Rollback]


THINKING EXERCISE -- PHASES 7 AND 8:

    1. You deploy a new version of your service to ECS. During the rolling deployment,
       users report intermittent 500 errors. After the deployment completes, errors stop.
       What is happening and how do you prevent it?

    2. Your container exits with code 137. What does this mean and what do you investigate?

    3. You have a background service (IHostedService) that processes messages from SQS.
       During a rolling deployment, how do you ensure messages are not lost?

    4. You push a new image to ECR with tag "v2.0". The old image was "v1.0". The
       deployment fails. How do you rollback to v1.0? What if you had used "latest"
       for both?


=========================================
SUMMARY MENTAL MODEL CHECKLIST
=========================================

Use this checklist to verify your understanding. If you can explain each item in your own words with a concrete example, you have internalized the material.

    CONTAINERS
    [ ] I can explain what a container is WITHOUT mentioning "lightweight VM"
    [ ] I understand namespaces (PID, network, mount) and what each isolates
    [ ] I understand cgroups and their role in resource limits
    [ ] I know why two containers on port 8080 do not conflict

    IMAGES AND LAYERS
    [ ] I can explain how image layers work and why order matters
    [ ] I know why csproj is copied before source code
    [ ] I understand multi-stage builds and why the SDK should not be in the final image
    [ ] I can estimate the impact of image size on deployment time

    NETWORKING
    [ ] I know why localhost does not work between containers
    [ ] I can set up a custom Docker network with DNS resolution
    [ ] I understand Docker Compose's automatic network creation
    [ ] I know the difference between container ports and host-mapped ports
    [ ] I understand 0.0.0.0 vs 127.0.0.1 for binding

    DOCKER COMPOSE
    [ ] I can write a docker-compose.yml from scratch for 2+ services + database
    [ ] I understand depends_on limitations and health check conditions
    [ ] I know how environment variables override appsettings.json
    [ ] I understand volumes for data persistence

    PRODUCTION READINESS
    [ ] I can create a .dockerignore file with the right exclusions
    [ ] I know how to run containers as non-root
    [ ] I understand image tagging strategies (immutable tags)
    [ ] I know where secrets should and should not live
    [ ] I understand layer optimization techniques

    ECS
    [ ] I can explain Task Definition, Service, Task, and Cluster
    [ ] I know the difference between EC2 and Fargate launch types
    [ ] I understand awsvpc networking mode
    [ ] I know how ALB routes traffic to ECS tasks
    [ ] I understand the two IAM roles (execution role vs task role)
    [ ] I can explain how secrets are injected from Secrets Manager
    [ ] I understand CloudWatch logging setup
    [ ] I can describe a rolling deployment step by step

    OPERATIONAL
    [ ] I understand SIGTERM handling and graceful shutdown in .NET
    [ ] I know why exec form ENTRYPOINT matters
    [ ] I can explain what happens when ECS stops a task
    [ ] I understand auto-scaling (service-level and cluster-level)
    [ ] I know the CI/CD flow from git push to running container


=========================================
SELF-EVALUATION TEST
=========================================

Answer these questions without looking at the guide. If you cannot answer one, go back and re-read that section.

FUNDAMENTAL QUESTIONS:

    1. What Linux kernel features make containers possible? Name two and explain what each does.

    2. Why does a container start in less than 1 second while a VM takes 30+ seconds?

    3. What is the difference between an image and a container?

    4. Why does this Dockerfile produce a larger image than necessary?
       FROM mcr.microsoft.com/dotnet/sdk:8.0
       COPY . .
       RUN dotnet restore
       RUN dotnet publish -c Release -o /app
       ENTRYPOINT ["dotnet", "/app/MyService.dll"]

    5. Your Dockerfile has EXPOSE 8080. You run the container without -p. Can you reach the app from your browser? Why or why not?

NETWORKING QUESTIONS:

    6. Two containers run on the same Docker Compose network. Container A tries Host=localhost to reach Container B. Why does it fail?

    7. How does Docker DNS resolution work on a custom bridge network?

    8. Why should your ASP.NET app bind to 0.0.0.0 instead of 127.0.0.1 inside a container?

    9. In docker-compose, service "api" needs to call service "worker" on port 8080. What URL does api use? What URL would a browser on the host machine use?

DATABASE QUESTIONS:

    10. You run docker-compose down followed by docker-compose up. Your PostgreSQL data is gone. What is missing from your configuration?

    11. What is the difference between a named volume and a bind mount?

    12. Why do you NOT use Docker volumes for databases in production?

ECS QUESTIONS:

    13. What is the difference between the ECS execution role and the task role?

    14. You deploy to Fargate and your container fails to start with "CannotPullContainerError." What could be wrong?

    15. Your ECS service has 3 tasks. You push a new task definition. Describe the rolling deployment process.

    16. What happens if the container health check fails in ECS?

    17. How does ECS inject secrets from AWS Secrets Manager into your container?

ADVANCED QUESTIONS:

    18. What is the difference between ENTRYPOINT ["dotnet", "app.dll"] and ENTRYPOINT dotnet app.dll? Why does it matter for graceful shutdown?

    19. Your container exits with code 137. What happened?

    20. During a rolling deployment, some requests get 502 errors. What is the likely cause and how do you fix it?

    21. Your .NET app runs as a background worker processing SQS messages. How do you handle graceful shutdown to avoid message loss?

    22. Why should you avoid using the "latest" tag for production deployments?


=========================================
7-DAY HANDS-ON ROADMAP
=========================================

DAY 1 -- CONTAINERS AND IMAGES

    Morning:
        Install Docker Desktop (if not installed)
        Run docker run -it ubuntu bash (explore the container filesystem)
        Run docker run -d -p 8080:80 nginx (map ports, visit localhost:8080)
        Inspect: docker ps, docker inspect, docker logs
        Run two nginx containers on different host ports -- verify no conflict

    Afternoon:
        Create a minimal ASP.NET Core 8 Web API (dotnet new webapi)
        Write a Dockerfile with multi-stage build
        Build and run it locally
        Access it via browser
        Experiment: remove WORKDIR, see what changes
        Experiment: change binding from 0.0.0.0 to 127.0.0.1, try to access from host

DAY 2 -- LAYERS AND OPTIMIZATION

    Morning:
        Build your image, note how long restore takes
        Change a line of C# code, rebuild -- observe layer caching
        Move COPY . . before RUN dotnet restore -- rebuild and compare times
        Move it back -- rebuild and verify caching works again
        Run docker history <image> -- inspect each layer size

    Afternoon:
        Create a .dockerignore file
        Compare image sizes with and without .dockerignore
        Try building with aspnet:8.0 vs aspnet:8.0-alpine -- compare sizes
        Push your image to Docker Hub (free account)
        Pull it on another machine or colleague's machine and run it

DAY 3 -- POSTGRESQL AND NETWORKING

    Morning:
        Run PostgreSQL in Docker: docker run -e POSTGRES_PASSWORD=test -p 5432:5432 postgres:16
        Connect to it from your host machine using a SQL client
        Create a table and insert data
        Stop and remove the container -- verify data is gone
        Run it again with a named volume -- verify data persists across restarts

    Afternoon:
        Create a docker-compose.yml with PostgreSQL and your .NET app
        Configure the connection string to use the service name as host
        Run docker-compose up and verify the app connects to the database
        Experiment: change Host=db to Host=localhost -- observe the error
        Add a health check to PostgreSQL and depends_on with condition: service_healthy

DAY 4 -- MULTI-SERVICE ARCHITECTURE

    Morning:
        Create a second microservice (e.g., a simple "orders" service)
        Add it to docker-compose.yml
        Have service A call service B via HTTP (using service name as hostname)
        Verify cross-service communication works
        Scale one service: docker compose up --scale api=3 -- make requests and observe

    Afternoon:
        Add health check endpoints to both .NET services (AddHealthChecks)
        Configure Docker Compose health checks
        Simulate a failure: stop the database -- observe health check behavior
        Add retry logic (EnableRetryOnFailure) -- restart database and observe recovery
        Review all logs with docker compose logs -f

DAY 5 -- PRODUCTION IMAGE PREPARATION

    Morning:
        Add a non-root user to your Dockerfile
        Build and run -- verify the app works as non-root
        Try writing to /etc from within the container -- verify permission denied
        Build with the chiseled base image -- try docker exec bash -- observe failure
        Review image size differences: standard vs alpine vs chiseled

    Afternoon:
        Implement structured JSON logging (AddJsonConsole)
        Run the container and inspect logs -- verify JSON format
        Set up an AWS free tier account (if you do not have one)
        Create an ECR repository
        Push your image to ECR
        Set up a lifecycle policy on ECR

DAY 6 -- DEPLOYING TO ECS

    Morning:
        Create an ECS cluster (Fargate)
        Write a task definition JSON (or use the AWS console wizard)
        Configure: image from ECR, port mapping, environment variables, logging
        Create a CloudWatch log group
        Run a standalone task -- check CloudWatch for logs
        Verify the task starts, runs, and you can see your app's output

    Afternoon:
        Create an ECS service with desired count = 2
        Create an ALB and target group
        Configure the service to register tasks with the ALB
        Access your app via the ALB DNS name
        Push a new image tag to ECR
        Update the task definition and trigger a rolling deployment
        Monitor the deployment in the ECS console

DAY 7 -- CONNECT TO RDS AND FULL PIPELINE

    Morning:
        Create an RDS PostgreSQL instance (free tier eligible)
        Configure security groups so ECS tasks can reach RDS
        Update your connection string (via Secrets Manager or environment variable)
        Deploy to ECS with RDS -- verify the app connects to the real database
        Run EF Core migrations against RDS (dotnet ef database update)

    Afternoon:
        Review everything you built this week
        Map every component to the mental model:
            Docker Compose service    --> ECS Task/Service
            Docker volume             --> RDS (managed persistence)
            Docker network            --> VPC + Security Groups
            docker-compose up         --> ECS Service create
            .env file                 --> Secrets Manager
        Write down 3 things that confused you and revisit those sections
        Draw the full architecture diagram from memory:
            Developer -> Git -> CI/CD -> ECR -> ECS -> ALB -> Internet
        Optional: Set up a basic GitHub Actions pipeline that builds, pushes to ECR,
        and updates the ECS service


END OF DOCUMENT
