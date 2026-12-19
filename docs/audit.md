# Assignment audit

Tested commit d88acc129851cf0986fcd0ec6be8f9ad41db5f20. The later documentation commit preserves that evidence. The project choice follows the original ID's last digit 8. No technical conflict with the assignment was found. The extra tests and configuration fields extend its scope. CoreWCF is a recommendation. MQTT and AMQP are optional and omitted.

## Verification commands

Run commands from the root after the README build. L starts a fresh local pair. P repeats the entire pipeline in the dedicated lab. E uses the guide's running interactive services. Evidence references are lines in [evidence/pipeline.log](../evidence/pipeline.log) unless otherwise linked. Local paths are shortened. All rows marked verified need no known correction for the listed check.

```powershell
# L
./scripts/key.ps1
dotnet Lab/bin/Debug/net10.0/Lab.dll local
# P
pwsh -NoProfile -File scripts/pipeline.ps1
# E
dotnet Lab/bin/Debug/net10.0/Lab.dll exercise
```

| Task and marks | Requirement | Files | Check and evidence | Status and open work |
|---|---|---|---|---|
| 1a · 1 | Two services, seeds, records, reset | assignment-config.json, Contracts/Rules.cs, Rentals/Transactions/RentalBook.cs, Credits/Reservations/Ledger.cs | L 42–55, 190–225 | Verified by fresh process runs |
| 1b · 1.5 | JSON CRUD, status codes, integer and range checks, charge and delta | Rentals/Program.cs, Rentals/Transactions/RentalBook.cs, Lab/Checks.cs | L 42–219 | Verified including exact depletion and rejected writes |
| 1c · 0.5 | Request and response examples | Rentals/openapi.json | L 42, inspect GET /openapi.json | JSON served and route checked, examples reviewed manually |
| 2a · 1 | Typed proto3 client and HTTP/2 server | Contracts/credits.proto, Contracts/Contracts.csproj, Credits/Program.cs, Credits/Reservations/CreditService.cs | L 8–15, 220–225 | Verified |
| 2b · 1 | Reserve, adjust, release once, insufficient capacity, outage and unchanged state | Credits/Reservations/Ledger.cs, Rentals/Transactions/RentalBook.cs, Lab/LocalPair.cs, Lab/LedgerTests.cs | L 65–90, 201–225 | Verified TCP interruption and recovery, direct receipt and delayed-call tests. No process crash or simulated success response |
| 3a · 1 | SOAP 1.1 over HTTP/1.1, WSDL, read through B | Rentals/Availability/Availability.cs, Rentals/Availability/availability.wsdl | L 42–62 | Verified XML and HTTP version, WSDL fetched |
| 3b · 1 | SOAP before and after REST plus Fault | clients/query.xml, Lab/Checks.cs | L 43–98 | Verified 4039 → 4033 and Client Fault |
| 4a · 1 | Persistent JSON subscription, validation and acknowledgement | Rentals/Notifications/Subscriptions.cs, Lab/StreamClient.cs | L 42–90 | Verified |
| 4b · 1 | Console connection, event fields, creation, adjustment, cancellation and silence | Lab/Program.cs, Lab/Checks.cs, Lab/StreamClient.cs | L 42–219 | Verified through the automated console client on one connection. Interactive watch available |
| 5a · 1 | Signed JWT for REST and upgrade, issuer, audience, expiry, invalid and absent tokens | Rentals/Program.cs, Lab/Program.cs, scripts/token.ps1 | L 18–42 | Verified six rejection cases on both interfaces and valid tokens |
| 5b · 1 | Administrator writes, 403, runtime secret, internal interfaces and port forward | Rentals/Program.cs, scripts/key.ps1, scripts/cluster.ps1, deploy/services.yaml | P 75–90, 180–202, 570 onward | Verified two role denials, secret creation and proxied tests |
| 6a · 1 | Tagged Docker builds, private network and calls | Credits/Dockerfile, Rentals/Dockerfile, scripts/containers.ps1 | P 226–569 | Verified both containers |
| 6b · 1 | Namespace, ConfigMap, Secret, DNS, deployments, services and replacement | deploy/namespace.yaml, deploy/services.yaml, scripts/cluster.ps1 | P 570–600 and PASS kubernetes | Verified different pod names and 1/1 Ready |
| 6c · 1 | Git commit, restore, build, tests before images, load, deploy and log | scripts/pipeline.ps1 | P 1–17, 225 onward | Successful path verified. Fail-fast settings reviewed, no deliberately broken deployment |
| 7a · 0.5 | Executable cross-interface results including failure invariants | Lab/Checks.cs, Lab/LedgerTests.cs, Lab/LocalPair.cs | L and P, [clean clone](../evidence/rehearsal.log) | Verified local, Docker and Kubernetes. Fault injection and direct concurrency run locally |
| 7b · 0.5 | Student modifies and tests during demonstration | docs/demo.md, Lab/Checks.cs | E, [rehearsal](../evidence/rehearsal.log) lines 17–43 | Rehearsed. Student must perform the live change and test |

Total rubric weight is 15. This is a verification record, not a grade. The lab deliberately uses one replica and volatile state. No external publication or course access was configured. Keep SCM-4019 private, grant the course team access before submitting only your GitHub profile URL. The original 17 December 2026 deadline has passed. Confirm late submission arrangements with the course team.
