# SCM-4019 · Equipment rental

An individual Software Configuration Management lab for assignment 4019. Use only dummy data in an isolated environment. The original deadline was 17 December 2026.

| Resource | Initial credits |
|---|---:|
| 4019-R1 | 4039 |
| 4019-R2 | 4044 |
| 4019-R3 | 4049 |

[assignment-config.json](assignment-config.json) holds the assignment, first capacity, per-resource seeds and inclusive 1–4 day range. The resources map supplies the actual balances. Keep initialCapacity equal to R1 when editing both. The calculation is implemented in Contracts/Rules.cs and described by creditRule. A positive integer quantity multiplied by integer days gives the required credits. No five-item limit applies.

## Architecture

```text
REST /rentals ─┐
SOAP /soap ────┼── Rentals (A, HTTP/1.1) ── typed h2c ── Credits (B, HTTP/2)
WS /ws ────────┘     Transactions                         Reservations
                     Availability                         Ledger + receipts
                     Notifications
```

Each feature lives with its own implementation. Contracts contains the proto and shared validation. A owns rental records. B owns all credit balances and reservations. Updating from 3 × 2 to 3 × 4 takes 6 more credits. Reducing to 2 × 1 returns 10. Equal costs change no credits. Cancellation retains the historical cost and releases the current reservation once. A serializes rental commands to keep record changes and notifications ordered. B locks each check and change together. Products use 64-bit arithmetic before capacity checks.

A sends an operation UUID per mutation with a three-second deadline. B caches the result for identical retries. After an uncertain transport failure A returns 503 and the next rental request resolves the previous operation through B. B either returns its receipt or blocks any delayed arrival. A publishes a recovered change only if confirmed. A 503 can mean a lost reply. Check the indicated rental ID before resubmitting POST. Independent POST attempts have distinct IDs. SOAP can see B's commit before reconciliation. A process crash can lose pending work. Records, receipts and closed IDs live in memory for the lab session. Single replicas, no persistence or guaranteed event delivery. Always restart both together after either is replaced. A slow subscriber can delay writes for up to the send timeout.

## Run on Windows

Install .NET 10 SDK, Git and PowerShell 7.4+ with native command error handling. Deployment also needs a running Linux Docker engine with virtualization, kind and kubectl. Example installation for a new machine with permission to install software

```powershell
winget install Microsoft.DotNet.SDK.10
winget install Git.Git
winget install Microsoft.PowerShell
winget install Docker.DockerDesktop
winget install Kubernetes.kind
winget install Kubernetes.kubectl
```

From a clone in PowerShell 7, run every command from the repository root. Keep ports 5019, 5419 and 5519 free. Internet access is needed for first restore and image downloads.

```powershell
dotnet restore --locked-mode
dotnet build --no-restore
./scripts/key.ps1
dotnet Lab/bin/Debug/net10.0/Lab.dll local
```

Local mode starts and stops both real processes. It places a TCP relay on 5519 so the test can sever connectivity without resetting either process. Run again for fresh data. Lab/Checks.cs drives REST, SOAP, JWT and WebSocket tests. Lab/LedgerTests.cs calls gRPC directly, including concurrent reservation and both reconciliation outcomes. An assertion failure exits nonzero.

For interactive work use the same shell for both processes so Rentals inherits the generated key. Each DLL can also run independently. Keep the shell open.

```powershell
$credits=Start-Process dotnet -ArgumentList 'Credits/bin/Debug/net10.0/Credits.dll' -WindowStyle Hidden -PassThru
./scripts/key.ps1
$rentals=Start-Process dotnet -ArgumentList 'Rentals/bin/Debug/net10.0/Rentals.dll' -WindowStyle Hidden -PassThru
$user=./scripts/token.ps1 User
$admin=./scripts/token.ps1 Administrator
$base='http://127.0.0.1:5019'
Invoke-RestMethod "$base/ready"
```

Tokens last 30 minutes. Use the signing key only in this local shell. No login, registry push or Git remote is required. BIND sets the listener, CREDITS_URL defaults to http://127.0.0.1:5419, RULES_FILE overrides the copied config. Leave cleartext interfaces on loopback or private networks. SOAP and gRPC trust that boundary. REST and the WebSocket upgrade require a signed Bearer token with issuer equipment-lab and audience rentals.

## Demonstrate the interfaces

Start a console subscriber in a background job, then use the REST and SOAP clients in the same terminal.

```powershell
$watch=Start-Job -WorkingDirectory $PWD.Path { dotnet Lab/bin/Debug/net10.0/Lab.dll watch 4019-R1 }
Start-Sleep 2
Receive-Job $watch
function Read-Equipment {
    curl.exe --http1.1 -sS -H 'Content-Type: text/xml' -H 'SOAPAction: "urn:equipment/GetAvailability"' --data-binary '@clients/query.xml' "$base/soap"
}
Read-Equipment
$u=@{Authorization="Bearer $user"}
$a=@{Authorization="Bearer $admin"}
$r=Invoke-RestMethod "$base/rentals" -Method Post -Headers $u -ContentType application/json -Body '{"resourceId":"4019-R1","quantity":3,"rentalDays":2}'
$url="$base/rentals/$($r.transactionId)"
Invoke-RestMethod $url -Headers $u
Read-Equipment
Invoke-RestMethod $url -Method Put -Headers $a -ContentType application/json -Body '{"quantity":3,"rentalDays":4}'
Invoke-RestMethod $url -Method Delete -Headers $a
Receive-Job $watch
Stop-Job $watch
Remove-Job $watch
```

Expect 4039 then 4033 in SOAP. Replace the ID in a copy of clients/query.xml with unknown to receive HTTP 500 and a SOAP Client Fault. The running contracts are GET /soap?wsdl and GET /openapi.json. See [WSDL](Rentals/Availability/availability.wsdl), [OpenAPI](Rentals/openapi.json) and [proto3](Contracts/credits.proto). The SOAP endpoint implements one document/literal operation using bounded .NET XML parsing. The optional CoreWCF dependency was unnecessary for this operation.

POST returns 201 and Location. GET, PUT and DELETE return 200 with a rental. PUT requires quantity and rentalDays and rejects a resource change. Invalid input returns 400, missing resources 404, insufficient credits or duplicate cancellation 409. Missing or invalid authentication returns 401. Only Administrator can PUT or DELETE, otherwise 403. Send `{"action":"subscribe","resourceId":"4019-R1"}` to /ws. Wait for subscribed. One resource per connection, latest valid subscription wins. Notifications contain transactionId, resourceId, eventType and remainingCapacity.

Reset interactive runs by stopping both, rebuilding after edits and repeating the start commands.

```powershell
Stop-Process -Id $rentals.Id,$credits.Id
Remove-Item Env:JWT_KEY
```

## Docker, kind and automation

The full pipeline starts from a clean Git commit. Reserve the dedicated scm-4019 cluster and namespace for this exercise. A run replaces its two named deployments and rotates its lab signing secret. Tests must pass before either image is built. Logs stay under .local until reviewed. Copy a reviewed log into evidence before committing it. Run in a separate PowerShell process to isolate environment changes.

```powershell
pwsh -NoProfile -File scripts/pipeline.ps1
```

For individual stages after a successful local test

```powershell
$tag=git rev-parse HEAD
./scripts/key.ps1
./scripts/containers.ps1 $tag
New-Item -Force -ItemType Directory .local | Out-Null
./scripts/cluster.ps1 $tag
```

The container script runs both docker build commands and starts a temporary bridge with DNS alias credits. Only Rentals publishes a loopback port. It runs the full HTTP suite then removes the test containers and network. The cluster script creates kind if necessary, checks the private kubeconfig, loads both tagged images, generates a ConfigMap from assignment-config.json, pipes a runtime Secret to kubectl, renders the SHA into deploy/services.yaml and replaces the pair. It records pod names before and after restart, waits for both deployments and runs the suite through a temporary port forward. Keep the same shell for token generation after manual deployment. A separate pipeline process discards the signing key when it exits.

```powershell
$env:KUBECONFIG="$PWD/.local/config"
kubectl config current-context
kubectl -n scm-4019 get pods,svc
kubectl -n scm-4019 port-forward --address 127.0.0.1 svc/rentals 5019:5019
# In another terminal with the same KUBECONFIG, only for direct gRPC testing
kubectl -n scm-4019 port-forward --address 127.0.0.1 svc/credits 5419:5419
```

Stop port forwarding with Ctrl+C. To discard this lab cluster and its data only

```powershell
kind delete cluster --name scm-4019 --kubeconfig "$PWD/.local/config"
Remove-Item Env:KUBECONFIG -ErrorAction SilentlyContinue
```

## Versions and attribution

Windows SDK 10.0.302, .NET and ASP.NET Core runtime 10.0.10, Git 2.56.0.windows.2, PowerShell 7.6.9, Docker CLI 29.10.2, kind 0.33.0, Kubernetes node 1.37.0, kubectl 1.36.1. Dockerfiles use Microsoft .NET 10.0 SDK and ASP.NET base tags. These tags can move. NuGet versions are locked per project. Direct packages include gRPC 2.76.0, Google.Protobuf 3.33.5, JwtBearer 10.0.10, Microsoft.Bcl.Cryptography 10.0.16 and System.IdentityModel.Tokens.Jwt 8.14.0.

Original requirements from Dr. Youssef Senousy's SCM Lectures 4–6 practical assignment and the supplied Equipment brief. OpenAI Codex assisted with architecture, implementation, tests, automation and writing. No student project material was used. The .NET libraries, Microsoft identity libraries, gRPC tooling, protobuf runtime and official container images are third-party dependencies. Generated stubs are produced at build time. Review the course's individual work and assistance rules before submission.

See [grading checks](docs/audit.md) and [Egyptian Arabic demonstration guide](docs/demo.md).
