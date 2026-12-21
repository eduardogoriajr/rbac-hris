# Employee Dashboard System

A seamless, desktop-based **Employee Dashboard & Portal** built with **WPF (Visual Basic)** and backed by **MySQL / MariaDB**. 

Designed for **IT 208**, this application provides employees with a unified, real-time interface to manage their daily attendance, work schedules, leave requests, performance evaluations, and automated payroll calculations.

---

## 🛠 Technology Stack & Requirements

| Component | Specification |
| :--- | :--- |
| **Language** | Visual Basic (.NET) |
| **UI Framework** | Windows Presentation Foundation (WPF) |
| **Target Runtime** | **.NET 9.0 Windows** (`net9.0-windows`) |
| **Database Engine** | MySQL 5.7+ / MariaDB 10.4+ (Default: XAMPP on Port 3306) |
| **ADO.NET Provider** | `MySqlConnector` (v3.0.0) |
| **Password Security** | `BCrypt.Net-Next` (v4.2.0) |
| **IDE** | Visual Studio 2022 / 2026 with *.NET Desktop Development* workload |

---

## 🗄 Database Setup & Import Guide

The complete database schema and pre-populated test data are stored in **`employee-1.sql`** located in the root directory.

### Prerequisites:
Ensure your local **XAMPP Control Panel** is open and the **MySQL** service is **Running** (Default port: `3306`).

---

### Option A: Import via phpMyAdmin (Web Browser)
1. Open your web browser and go to:  
   `http://localhost/phpmyadmin`
2. Click the **Databases** tab at the top.
3. Under **Create database**, enter `employee` as the database name and choose `utf8mb4_general_ci`, then click **Create**.
4. Select the newly created `employee` database from the left sidebar.
5. Click the **Import** tab at the top menu.
6. Click **Choose File** and select `employee-1.sql` from this repository.
7. Scroll to the bottom and click **Import** (or **Go**).
8. Once imported, all 10 tables (`employees`, `account`, `attendance`, `payroll`, `schedule`, `schedule_template`, `leave_request`, `performance`, `notification`, and `department`) will be ready.

---

### Option B: Import via Command Prompt / Terminal
Open Command Prompt (`cmd.exe`) or PowerShell and run:

```cmd
mysql -u root -e "CREATE DATABASE IF NOT EXISTS employee;"
mysql -u root employee < "employee-1.sql"
```

*(If `mysql` is not in your PATH, use the full path: `C:\xampp\mysql\bin\mysql.exe -u root employee < "employee-1.sql"`)*.

---

## ⚙ Database Connection Configuration

The database connection is managed in `Employee_Dashboard/DatabaseHelper.vb`:

```vb
Private Shared ReadOnly ConnectionString As String = 
    "Server=127.0.0.1;Port=3306;Database=employee;Uid=root;Pwd=;AllowZeroDateTime=True;ConvertZeroDateTime=True;"
```

* **Host**: `127.0.0.1` (localhost)
* **Port**: `3306`
* **Database**: `employee`
* **Username**: `root`
* **Password**: *(Blank / None by default in XAMPP)*

If your MySQL instance uses a different root password or port, simply update `ConnectionString` in `DatabaseHelper.vb`.

---

## 🚀 How to Run the Project in Visual Studio

1. Double-click **`Employee_Dashboard.slnx`** to open the solution in Visual Studio.
2. In the top toolbar, ensure the build configuration is set to **Debug** or **Release** and target is **Any CPU**.
3. Press **F5** (or click the green **▶ Start** button).
4. The application will compile and launch the **Login** window.

---

## 👥 Pre-Configured Demo Accounts (6-Account RBAC Dataset)

> **Seed Password for All 6 Accounts**: `password123` (automatically upgraded to a salted **BCrypt** hash on first successful login).

| Employee ID | Username | Role | Department | Job Title |
| :---: | :---: | :--- | :--- | :--- |
| **1** | `Employee1` | `employee` | Operations (Dept 1) | Operations Staff |
| **2** | `Employee2` | `employee` | Operations (Dept 1) | Operations Senior |
| **3** | `Employee3` | `employee` | Finance & HR (Dept 2) | Finance Associate |
| **4** | `Manager` | `manager` | Operations (Dept 1) | Department Manager |
| **5** | `HR` | `hr_payroll` | Finance & HR (Dept 2) | HR & Payroll Officer |
| **6** | `Admin` | `it_admin` | Operations (Dept 1) | System Administrator |

---

## ✨ Implemented System Modules

* **Login & Registration Request**: Secure authentication against MySQL credentials with password unmasking; dedicated registration request form saving to `account_request`.
* **Live Overview Homepage**: Real-time digital clock, 1-click **Time In / Time Out** daily attendance logging, 4 key KPI metric cards, and recent activity previews.
* **Personal Profile Management**: Displays job role, department, base salary, and employment level. Features an interactive **Edit Details** mode with confirmation dialogs to update personal information directly in the database.
* **Performance Evaluation**: Visual rating stars (1 to 5) and manager feedback narrative review.
* **Schedule & Shift Registration**: View confirmed work schedules, or select a date and register for available shift templates (Early, Regular, Mid, Late).
* **Automated Attendance Records**: Automatic comparison of clocked hours against scheduled shift duration, classifying records into **"On Time"**, **"Overtime"**, **"Undertime"**, **"Absent"**, or **"On Leave"**.
* **Leave Application System**: File Paid, Sick, or Unpaid leaves with inclusive dates and reason; track approval status history in real-time.
* **Payroll & Salary Calculator**: Itemized computation of Gross Earnings (Base Pay + Overtime Pay @ 125% + Paid Leave Credit + 13th Month Accrual + Holiday Pay) minus statutory deductions (SSS, PhilHealth, Pag-IBIG, Withholding Tax, and Tardiness/Undertime), generating a printable **Official Payslip Summary**.
* **Notifications & Activity Alerts**: Header unread badge indicator, category filtering (All / Unread / Read), mark as read, delete, and automated 30-day cleanup.
