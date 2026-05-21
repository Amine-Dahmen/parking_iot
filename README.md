# ParkingIoT

Smart parking system built with .NET microservices, MQTT (IoT sensors), RabbitMQ (alerts), and an API Gateway with JWT authentication.

## Architecture


| Component                | Role                                   | Port   |
| ------------------------ | -------------------------------------- | ------ |
| MQTT broker              | Sensor messages (places, CO₂)          | `1883` |
| RabbitMQ                 | Occupancy alerts (fanout exchange)     | `5672` |
| **ServicePlaces**        | Places API + MQTT consumer             | `5001` |
| **ServiceQualite**       | Air quality API + MQTT consumer        | `5002` |
| **ServiceNotifications** | Alerts from RabbitMQ                   | `5003` |
| **ApiGateway**           | JWT auth + reverse proxy               | `5000` |
| **CapteurSimule**        | Simulated IoT sensors (MQTT publisher) | —      |
| **ClientConsole**        | Demo client via gateway                | —      |
| **Subscriber**           | MQTT dashboard (optional)              | —      |


```
CapteurSimule ──MQTT──► ServicePlaces / ServiceQualite
                              │
                              └──RabbitMQ──► ServiceNotifications
                                                    ▲
ClientConsole ──HTTP──► ApiGateway ──HTTP──► Services (5001–5003)
```

> **Note:** `ParkingApi`, `ParkingGrpc`, and `ParkingGrpcClient` are separate lab/demo projects. `ParkingGrpc` also binds to port `5000` and conflicts with the gateway — do not run both without changing a port.

## Prerequisites

- [.NET SDK 8.0](https://dotnet.microsoft.com/download) (for `ServicePlaces`)
- [.NET SDK 10.0](https://dotnet.microsoft.com/download) (for other projects)
- **MQTT broker** on `localhost:1883` — e.g. [Eclipse Mosquitto](https://mosquitto.org/download/) or:
  ```bash
  docker run -p 1883:1883 eclipse-mosquitto
  ```
- **RabbitMQ** on `localhost` — e.g. [Windows installer](https://www.rabbitmq.com/docs/install-windows) or:
  ```bash
  docker run -d -p 5672:5672 -p 15672:15672 rabbitmq:3-management
  ```

Verify SDKs:

```powershell
dotnet --list-sdks
```

## Build

```powershell
cd ParkingIoT
dotnet restore ParkingIoT.slnx
dotnet build ParkingIoT.slnx
```

## Run (step by step)

### 1. Start infrastructure

Ensure the MQTT broker and RabbitMQ are running **before** any .NET service.

### 2. Start backend services

Open **one terminal per service**, in this order:

```powershell
# Terminal 1 — Places (http://localhost:5001, Swagger at /swagger)
cd ServicePlaces
dotnet run

# Terminal 2 — Air quality (http://localhost:5002)
cd ServiceQualite
dotnet run

# Terminal 3 — Notifications (http://localhost:5003)
cd ServiceNotifications
dotnet run

# Terminal 4 — API Gateway (http://localhost:5000, Swagger at /swagger)
cd ApiGateway
dotnet run
```

### 3. Start the IoT simulator

```powershell
cd CapteurSimule
dotnet run
```

Publishes MQTT topics such as `parking/places/#` and `parking/qualite/co2` every few seconds. You should see a successful broker connection in the console.

### 4. Run the demo client (optional)

```powershell
cd ClientConsole
dotnet run
```

Calls the gateway: login → places → stats → air quality → alerts.

### 5. MQTT dashboard (optional)

```powershell
cd Subscriber
dotnet run
```

Subscribes to `parking/places/#` and prints live updates.

## Visual Studio

1. Open `ParkingIoT.slnx`
2. Solution → **Set Startup Projects** → **Multiple startup projects**
3. Set **Start** for: `ServicePlaces`, `ServiceQualite`, `ServiceNotifications`, `ApiGateway`
4. Start MQTT and RabbitMQ first, then press **F5**
5. Run `CapteurSimule` and `ClientConsole` in separate debug sessions

## Authentication

The gateway exposes `POST /auth/login`. Demo users (in-memory):


| Username    | Password   | Role          |
| ----------- | ---------- | ------------- |
| `admin`     | `admin123` | Administrator |
| `operateur` | `oper456`  | Operator      |
| `lecteur`   | `read789`  | Reader        |


Example (PowerShell):

```powershell
$login = Invoke-RestMethod -Method Post -Uri "http://localhost:5000/auth/login" `
  -ContentType "application/json" `
  -Body '{"username":"operateur","password":"oper456"}'

Invoke-RestMethod -Uri "http://localhost:5000/api/places" `
  -Headers @{ Authorization = "Bearer $($login.token)" }
```

Protected routes require the JWT in the `Authorization: Bearer <token>` header. Swagger on the gateway includes an **Authorize** button for testing.

## API routes (via gateway)


| Path               | Backend                       |
| ------------------ | ----------------------------- |
| `POST /auth/login` | Gateway (no token required)   |
| `/api/places`      | ServicePlaces (`5001`)        |
| `/api/qualite`     | ServiceQualite (`5002`)       |
| `/api/notif`       | ServiceNotifications (`5003`) |


Direct service Swagger:

- Gateway: [http://localhost:5000/swagger](http://localhost:5000/swagger)
- Places: [http://localhost:5001/swagger](http://localhost:5001/swagger)

## Configuration

Key settings live in each project's `appsettings.json`:

- **ServicePlaces** — `Mqtt:Host`, `Mqtt:Port` (default `1883`), `RabbitMq:Host`
- **ApiGateway** — `Gateway:Routes`, JWT secret, rate limit (`MaxRequestsPerMinute`: 20)
- **ServiceQualite** / **ServiceNotifications** — `Urls` and RabbitMQ host

HTTPS for ServicePlaces uses `ServicePlaces/certs/server.pfx` (password in `appsettings.json`). For local development, HTTP on port `5001` is enough.

## Troubleshooting


| Problem                   | Likely cause                                                    |
| ------------------------- | --------------------------------------------------------------- |
| MQTT connection failed    | Broker not running on `1883`                                    |
| RabbitMQ error on startup | RabbitMQ service not started                                    |
| Gateway 502/503           | One of services `5001`–`5003` is down                           |
| Port already in use       | Another process on `5000`–`5003` (e.g. `ParkingGrpc`)           |
| HTTPS certificate error   | Use `http://localhost:5001` or ensure `certs/server.pfx` exists |


## Solution projects


| Project                             | Description                                    |
| ----------------------------------- | ---------------------------------------------- |
| `ApiGateway`                        | JWT, rate limiting, reverse proxy              |
| `ServicePlaces`                     | Parking spots, MQTT ingestion, RabbitMQ alerts |
| `ServiceQualite`                    | CO₂ / air quality from MQTT                    |
| `ServiceNotifications`              | Consumes RabbitMQ `parking.alertes`            |
| `CapteurSimule`                     | Simulated sensor publisher                     |
| `ClientConsole`                     | End-to-end API demo                            |
| `Subscriber`                        | Console MQTT subscriber                        |
| `ParkingApi`                        | Standalone REST API (separate demo)            |
| `ParkingGrpc` / `ParkingGrpcClient` | gRPC streaming demo                            |
| `ParkingConsole`                    | Console client variant                         |
| `ParkingRabbitMQ/`                  | Separate solution (event store / history)      |


## License

Academic / course project — see your institution's guidelines for reuse.