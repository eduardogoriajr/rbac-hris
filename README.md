# rbac-hris

Role-based HR and payroll desktop app built with WPF (VB.NET) and MySQL 8.0.

Enforces least-privilege access control, department scoping for managers, SQL-level salary column masking, automatic BCrypt password hashing on first login, and append-only audit logging.

## Architecture

```mermaid
flowchart LR
    UI["WPF Views"]
    Session["UserSession (RBAC)"]
    DB["DatabaseHelper (Guards & Audit)"]
    MySQL[("MySQL 8.0")]

    UI --> Session
    UI --> DB
    DB --> Session
    DB --> MySQL
```

## Security Model

- **Roles & Permissions:** `Employee`, `Manager`, `HrPayroll`, and `ItAdmin` mapped to 15 capabilities in `UserSession.vb`.
- **Query-Level Guards:** Authorization is checked in `DatabaseHelper.vb` before querying or updating payroll, schedules, leave requests, roles, and audit logs.
- **Department Scoping:** `Manager` (Dept 1: Operations) can only view/schedule/approve `Employee1` and `Employee2`. Access to `Employee3` (Dept 2: Finance & HR) is denied and logged.
- **Column Masking:** `base_salary` is omitted from SQL `SELECT` queries for `Manager` and `ItAdmin`.
- **Audit Logging:** `audit_logs` is append-only (no `UPDATE`/`DELETE` helpers) and records `ALLOWED` and `DENIED` events in UTC without storing raw salary figures or credentials.
- **Password Hashing:** Seed accounts upgrade from plaintext `password123` to salted BCrypt hashes on first login.

## Quickstart

### 1. Start MySQL 8.0

```bash
cp .env.example .env
docker compose up -d
```

`employee-1.sql` initializes the schema and demo accounts on first boot. You can also import `employee-1.sql` directly into XAMPP MySQL/MariaDB.

### 2. Run the App

Open `rbac-hris.slnx` in Visual Studio (.NET Desktop Development workload) and press **F5**.

## Demo Accounts

Password for all accounts: `password123` (hashed with BCrypt after first login).

| ID | Username | Role | Department | Title |
| :---: | :---: | :--- | :--- | :--- |
| 1 | `Employee1` | `employee` | Operations (1) | Operations Staff |
| 2 | `Employee2` | `employee` | Operations (1) | Operations Senior |
| 3 | `Employee3` | `employee` | Finance & HR (2) | Finance Associate |
| 4 | `Manager` | `manager` | Operations (1) | Department Manager |
| 5 | `HR` | `hr_payroll` | Finance & HR (2) | HR & Payroll Officer |
| 6 | `Admin` | `it_admin` | Operations (1) | System Administrator |

## Cloud Blueprint

[`terraform/main.tf`](terraform/main.tf) models the backend on GCP (validated in CI, not applied):

| Local | GCP |
| :--- | :--- |
| `UserSession` + `DatabaseHelper` guards | Cloud IAM |
| `audit_logs` table | Cloud Audit Logs |
| `.env.example` | Secret Manager |
| `docker-compose.yml` (MySQL 8.0) | Cloud SQL (MySQL 8.0) |

## CI

[`.github/workflows/ci.yml`](.github/workflows/ci.yml) runs on pushes and PRs to `main`:
- Rejects tracked `.env`, `.vs/`, `bin/`, or `obj/` files
- Imports `employee-1.sql` into a MySQL 8.0 service container
- Runs `terraform fmt -check`, `terraform init -backend=false`, and `terraform validate`
