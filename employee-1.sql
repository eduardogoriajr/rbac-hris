-- RBAC-HRIS Database Schema & 6-Account Seed
-- 2 Departments | 6 Role Accounts | Pay-Period Payroll | Attendance Corrections | Append-Only audit_logs

SET SQL_MODE = "NO_AUTO_VALUE_ON_ZERO";
START TRANSACTION;
SET time_zone = "+00:00";

CREATE DATABASE IF NOT EXISTS `employee` DEFAULT CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci;
USE `employee`;

SET FOREIGN_KEY_CHECKS = 0;

DROP TABLE IF EXISTS `audit_logs`;
DROP TABLE IF EXISTS `attendance_correction`;
DROP TABLE IF EXISTS `notification`;
DROP TABLE IF EXISTS `performance`;
DROP TABLE IF EXISTS `payroll`;
DROP TABLE IF EXISTS `leave_request`;
DROP TABLE IF EXISTS `account_request`;
DROP TABLE IF EXISTS `schedule`;
DROP TABLE IF EXISTS `schedule_template`;
DROP TABLE IF EXISTS `attendance`;
DROP TABLE IF EXISTS `account`;
DROP TABLE IF EXISTS `employees`;
DROP TABLE IF EXISTS `job_position`;
DROP TABLE IF EXISTS `department`;

SET FOREIGN_KEY_CHECKS = 1;

CREATE TABLE `department` (
  `departmentID` int(11) NOT NULL AUTO_INCREMENT,
  `employeeID` int(11) DEFAULT NULL,
  `department_name` varchar(105) NOT NULL,
  PRIMARY KEY (`departmentID`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

INSERT INTO `department` (`departmentID`, `employeeID`, `department_name`) VALUES
(1, 4, 'Operations'),
(2, 5, 'Finance & HR');

CREATE TABLE `job_position` (
  `jobroleID` int(11) NOT NULL AUTO_INCREMENT,
  `job_title` varchar(55) NOT NULL,
  `base_salary` double NOT NULL,
  PRIMARY KEY (`jobroleID`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

INSERT INTO `job_position` (`jobroleID`, `job_title`, `base_salary`) VALUES
(1, 'Operations Staff', 25000),
(2, 'Operations Senior', 28000),
(3, 'Finance Associate', 32000),
(4, 'Department Manager', 44000),
(5, 'HR & Payroll Officer', 45000),
(6, 'System Administrator', 48000);

CREATE TABLE `employees` (
  `employeeID` int(11) NOT NULL AUTO_INCREMENT,
  `departmentID` int(11) NOT NULL,
  `jobroleID` int(11) NOT NULL,
  `firstname` varchar(55) NOT NULL,
  `lastname` varchar(55) NOT NULL,
  `email` varchar(155) NOT NULL,
  `contact` varchar(15) NOT NULL,
  `status` enum('active','retired','on leave') NOT NULL DEFAULT 'active',
  `employeelevel` enum('Flexible','Fixed') NOT NULL DEFAULT 'Fixed',
  PRIMARY KEY (`employeeID`),
  KEY `jobroleID` (`jobroleID`),
  KEY `departmentID` (`departmentID`),
  CONSTRAINT `employees_ibfk_1` FOREIGN KEY (`departmentID`) REFERENCES `department` (`departmentID`) ON UPDATE CASCADE,
  CONSTRAINT `employees_ibfk_2` FOREIGN KEY (`jobroleID`) REFERENCES `job_position` (`jobroleID`) ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

INSERT INTO `employees` (`employeeID`, `departmentID`, `jobroleID`, `firstname`, `lastname`, `email`, `contact`, `status`, `employeelevel`) VALUES
(1, 1, 1, 'Employee', 'One', 'employee1@example.com', '09170000001', 'active', 'Fixed'),
(2, 1, 2, 'Employee', 'Two', 'employee2@example.com', '09170000002', 'active', 'Flexible'),
(3, 2, 3, 'Employee', 'Three', 'employee3@example.com', '09170000003', 'active', 'Fixed'),
(4, 1, 4, 'Ops', 'Manager', 'manager@example.com', '09170000004', 'active', 'Fixed'),
(5, 2, 5, 'HR', 'Officer', 'hr@example.com', '09170000005', 'active', 'Fixed'),
(6, 1, 6, 'System', 'Admin', 'admin@example.com', '09170000006', 'active', 'Fixed');

ALTER TABLE `department`
  ADD CONSTRAINT `department_ibfk_1` FOREIGN KEY (`employeeID`) REFERENCES `employees` (`employeeID`) ON DELETE SET NULL ON UPDATE CASCADE;

CREATE TABLE `account` (
  `accountID` int(11) NOT NULL AUTO_INCREMENT,
  `employeeID` int(11) NOT NULL,
  `username` varchar(55) NOT NULL,
  `password` varchar(255) NOT NULL,
  `role` varchar(20) NOT NULL DEFAULT 'employee',
  PRIMARY KEY (`accountID`),
  UNIQUE KEY `username_unique` (`username`),
  KEY `employeeID` (`employeeID`),
  CONSTRAINT `account_ibfk_1` FOREIGN KEY (`employeeID`) REFERENCES `employees` (`employeeID`) ON DELETE CASCADE ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

-- Seed password is password123 (automatically upgraded to salted BCrypt on first login)
INSERT INTO `account` (`accountID`, `employeeID`, `username`, `password`, `role`) VALUES
(1, 1, 'Employee1', 'password123', 'employee'),
(2, 2, 'Employee2', 'password123', 'employee'),
(3, 3, 'Employee3', 'password123', 'employee'),
(4, 4, 'Manager', 'password123', 'manager'),
(5, 5, 'HR', 'password123', 'hr_payroll'),
(6, 6, 'Admin', 'password123', 'it_admin');

CREATE TABLE `account_request` (
  `requestID` int(11) NOT NULL AUTO_INCREMENT,
  `firstname` varchar(55) NOT NULL,
  `lastname` varchar(55) NOT NULL,
  `email` varchar(155) NOT NULL,
  `contact` varchar(15) NOT NULL,
  `username` varchar(55) NOT NULL,
  `password` varchar(255) NOT NULL,
  `status` enum('Pending','Approved','Rejected') NOT NULL DEFAULT 'Pending',
  `created_at` datetime NOT NULL DEFAULT current_timestamp(),
  `decided_at` datetime DEFAULT NULL,
  PRIMARY KEY (`requestID`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

INSERT INTO `account_request` (`requestID`, `firstname`, `lastname`, `email`, `contact`, `username`, `password`, `status`, `created_at`, `decided_at`) VALUES
(1, 'Applicant1', 'Demo', 'applicant1@example.com', '09175550001', 'applicant1_demo', 'password123', 'Pending', '2026-12-10 14:30:00', NULL),
(2, 'Applicant2', 'Demo', 'applicant2@example.com', '09175550002', 'applicant2_demo', 'password123', 'Pending', '2026-12-11 09:15:00', NULL),
(3, 'Applicant3', 'Demo', 'applicant3@example.com', '09175550003', 'applicant3_demo', 'password123', 'Approved', '2026-12-09 11:00:00', '2026-12-09 16:00:00');

CREATE TABLE `schedule_template` (
  `templateID` int(11) NOT NULL AUTO_INCREMENT,
  `label` varchar(55) NOT NULL,
  `start_time` time NOT NULL,
  `no_of_hours` int(11) NOT NULL,
  PRIMARY KEY (`templateID`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

INSERT INTO `schedule_template` (`templateID`, `label`, `start_time`, `no_of_hours`) VALUES
(1, 'Early Shift', '07:00:00', 8),
(2, 'Regular Shift', '08:00:00', 8),
(3, 'Mid Shift', '09:00:00', 8),
(4, 'Late Shift', '11:00:00', 6);

CREATE TABLE `schedule` (
  `scheduleID` int(11) NOT NULL AUTO_INCREMENT,
  `employeeID` int(11) NOT NULL,
  `date` date NOT NULL,
  `time` time NOT NULL,
  `no_of_hours` int(11) NOT NULL,
  PRIMARY KEY (`scheduleID`),
  KEY `employeeID` (`employeeID`),
  CONSTRAINT `schedule_ibfk_1` FOREIGN KEY (`employeeID`) REFERENCES `employees` (`employeeID`) ON DELETE CASCADE ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

INSERT INTO `schedule` (`scheduleID`, `employeeID`, `date`, `time`, `no_of_hours`) VALUES
(1, 1, '2026-12-14', '08:00:00', 8),
(2, 1, '2026-12-15', '08:00:00', 8),
(3, 1, '2026-12-16', '08:00:00', 8),
(4, 2, '2026-12-14', '09:00:00', 8),
(5, 2, '2026-12-15', '09:00:00', 8),
(6, 3, '2026-12-14', '08:00:00', 8),
(7, 3, '2026-12-15', '08:00:00', 8),
(8, 4, '2026-12-14', '08:00:00', 8),
(9, 5, '2026-12-14', '08:00:00', 8),
(10, 6, '2026-12-14', '08:00:00', 8);

CREATE TABLE `attendance` (
  `attendanceID` int(11) NOT NULL AUTO_INCREMENT,
  `employeeID` int(11) NOT NULL,
  `date` date NOT NULL,
  `timein` time NOT NULL,
  `timeout` time DEFAULT NULL,
  PRIMARY KEY (`attendanceID`),
  KEY `attendance_ibfk_1` (`employeeID`),
  CONSTRAINT `attendance_ibfk_1` FOREIGN KEY (`employeeID`) REFERENCES `employees` (`employeeID`) ON DELETE CASCADE ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

INSERT INTO `attendance` (`attendanceID`, `employeeID`, `date`, `timein`, `timeout`) VALUES
(1, 1, '2026-12-14', '08:00:00', '17:00:00'),
(2, 1, '2026-12-15', '08:05:00', '16:05:00'),
(3, 1, '2026-12-16', '08:30:00', '15:30:00'),
(4, 2, '2026-12-14', '09:00:00', '17:00:00'),
(5, 2, '2026-12-15', '08:55:00', '17:30:00'),
(6, 3, '2026-12-14', '08:00:00', '16:00:00'),
(7, 4, '2026-12-14', '08:00:00', '17:00:00'),
(8, 5, '2026-12-14', '08:00:00', '16:00:00'),
(9, 6, '2026-12-14', '08:00:00', '16:00:00');

CREATE TABLE `attendance_correction` (
  `correctionID` int(11) NOT NULL AUTO_INCREMENT,
  `attendanceID` int(11) NOT NULL,
  `employeeID` int(11) NOT NULL,
  `requested_timein` time DEFAULT NULL,
  `requested_timeout` time DEFAULT NULL,
  `reason` text NOT NULL,
  `status` enum('Pending','Approved','Rejected') NOT NULL DEFAULT 'Pending',
  `created_at` datetime NOT NULL DEFAULT current_timestamp(),
  `decided_at` datetime DEFAULT NULL,
  PRIMARY KEY (`correctionID`),
  KEY `idx_corr_emp` (`employeeID`),
  KEY `idx_corr_att` (`attendanceID`),
  CONSTRAINT `att_corr_ibfk_1` FOREIGN KEY (`attendanceID`) REFERENCES `attendance` (`attendanceID`) ON DELETE CASCADE ON UPDATE CASCADE,
  CONSTRAINT `att_corr_ibfk_2` FOREIGN KEY (`employeeID`) REFERENCES `employees` (`employeeID`) ON DELETE CASCADE ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

INSERT INTO `attendance_correction` (`correctionID`, `attendanceID`, `employeeID`, `requested_timein`, `requested_timeout`, `reason`, `status`, `created_at`, `decided_at`) VALUES
(1, 3, 1, '08:00:00', '16:00:00', 'Biometric terminal delayed morning tap-in.', 'Pending', '2026-12-16 17:00:00', NULL);

CREATE TABLE `leave_request` (
  `leaveID` int(11) NOT NULL AUTO_INCREMENT,
  `employeeID` int(11) NOT NULL,
  `leave_type` enum('Paid','Sick','Unpaid') NOT NULL,
  `date_from` date NOT NULL,
  `date_to` date NOT NULL,
  `reason` text NOT NULL,
  `status` enum('Pending','Approved','Rejected') NOT NULL DEFAULT 'Pending',
  `created_at` datetime NOT NULL DEFAULT current_timestamp(),
  `decided_at` datetime DEFAULT NULL,
  PRIMARY KEY (`leaveID`),
  KEY `employeeID` (`employeeID`),
  CONSTRAINT `leave_request_ibfk_1` FOREIGN KEY (`employeeID`) REFERENCES `employees` (`employeeID`) ON DELETE CASCADE ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

INSERT INTO `leave_request` (`leaveID`, `employeeID`, `leave_type`, `date_from`, `date_to`, `reason`, `status`, `created_at`, `decided_at`) VALUES
(1, 1, 'Paid', '2026-12-22', '2026-12-22', 'Family event attendance', 'Pending', '2026-12-15 10:20:00', NULL),
(2, 2, 'Sick', '2026-12-23', '2026-12-23', 'Routine medical checkup', 'Pending', '2026-12-16 09:00:00', NULL),
(3, 3, 'Paid', '2026-12-28', '2026-12-29', 'Year-end vacation leave', 'Pending', '2026-12-16 14:15:00', NULL),
(4, 1, 'Paid', '2026-12-05', '2026-12-05', 'Personal errand', 'Approved', '2026-12-01 08:30:00', '2026-12-02 10:00:00');

CREATE TABLE `payroll` (
  `payID` int(11) NOT NULL AUTO_INCREMENT,
  `employeeID` int(11) NOT NULL,
  `jobroleID` int(11) NOT NULL,
  `scheduleID` int(11) DEFAULT NULL,
  `attendanceID` int(11) DEFAULT NULL,
  `pay_period_start` date NOT NULL DEFAULT '2026-12-01',
  `pay_period_end` date NOT NULL DEFAULT '2026-12-31',
  `sss` double NOT NULL,
  `philhealth` double NOT NULL,
  `pagibig` double NOT NULL,
  `overtime_hours` double NOT NULL DEFAULT 0,
  `undertime_hours` double NOT NULL DEFAULT 0,
  `gross_pay` double NOT NULL DEFAULT 0,
  `withholding_tax` double NOT NULL DEFAULT 0,
  `net_pay` double NOT NULL DEFAULT 0,
  `status` enum('Draft','Finalized') NOT NULL DEFAULT 'Draft',
  PRIMARY KEY (`payID`),
  KEY `employeeID` (`employeeID`),
  KEY `jobroleID` (`jobroleID`),
  KEY `idx_payroll_period` (`pay_period_start`, `pay_period_end`),
  CONSTRAINT `payroll_ibfk_1` FOREIGN KEY (`employeeID`) REFERENCES `employees` (`employeeID`) ON DELETE CASCADE ON UPDATE CASCADE,
  CONSTRAINT `payroll_ibfk_2` FOREIGN KEY (`jobroleID`) REFERENCES `job_position` (`jobroleID`) ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

INSERT INTO `payroll` (`payID`, `employeeID`, `jobroleID`, `scheduleID`, `attendanceID`, `pay_period_start`, `pay_period_end`, `sss`, `philhealth`, `pagibig`, `overtime_hours`, `undertime_hours`, `gross_pay`, `withholding_tax`, `net_pay`, `status`) VALUES
(1, 1, 1, 1, 1, '2026-11-01', '2026-11-30', 1125, 625, 200, 0, 0, 25000, 332.55, 22717.45, 'Finalized'),
(2, 1, 1, 1, 1, '2026-12-01', '2026-12-31', 1125, 625, 200, 1, 1, 25177.56, 359.18, 22868.38, 'Draft'),
(3, 2, 2, 4, 4, '2026-12-01', '2026-12-31', 1260, 700, 200, 0.5, 0, 28099.43, 765.91, 25173.52, 'Draft'),
(4, 3, 3, 6, 6, '2026-12-01', '2026-12-31', 1440, 800, 200, 0, 0, 32000, 1309.05, 28250.95, 'Draft'),
(5, 4, 4, 8, 7, '2026-12-01', '2026-12-31', 1980, 1100, 200, 1, 0, 44312.50, 3352.30, 37680.20, 'Draft'),
(6, 5, 5, 9, 8, '2026-12-01', '2026-12-31', 2025, 1125, 200, 0, 0, 45000, 3538.40, 38111.60, 'Draft'),
(7, 6, 6, 10, 9, '2026-12-01', '2026-12-31', 2160, 1200, 200, 0, 0, 48000, 4098.40, 40341.60, 'Draft');

CREATE TABLE `performance` (
  `performanceID` int(11) NOT NULL AUTO_INCREMENT,
  `employeeID` int(11) NOT NULL,
  `attendanceID` int(11) DEFAULT NULL,
  `performance_rating` int(2) NOT NULL,
  `performance_review` text NOT NULL,
  PRIMARY KEY (`performanceID`),
  KEY `employeeID` (`employeeID`),
  CONSTRAINT `performance_ibfk_1` FOREIGN KEY (`employeeID`) REFERENCES `employees` (`employeeID`) ON DELETE CASCADE ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

INSERT INTO `performance` (`performanceID`, `employeeID`, `attendanceID`, `performance_rating`, `performance_review`) VALUES
(1, 1, 1, 4, 'Consistently completes daily operations tasks accurately and on time.'),
(2, 2, 4, 5, 'Strong mentoring and reliable execution on peak operations shifts.'),
(3, 3, 6, 4, 'Thorough financial reconciliations and timely reporting.'),
(4, 4, 7, 5, 'Effective team scheduling and strong department coordination.'),
(5, 5, 8, 5, 'Accurate payroll runs and strict compliance with statutory schedules.'),
(6, 6, 9, 5, 'Maintains system security, role assignments, and audit log integrity.');

CREATE TABLE `notification` (
  `notifID` int(11) NOT NULL AUTO_INCREMENT,
  `employeeID` int(11) NOT NULL,
  `message` text NOT NULL,
  `is_read` tinyint(1) NOT NULL DEFAULT 0,
  `created_at` datetime NOT NULL DEFAULT current_timestamp(),
  PRIMARY KEY (`notifID`),
  KEY `employeeID` (`employeeID`),
  CONSTRAINT `notification_ibfk_1` FOREIGN KEY (`employeeID`) REFERENCES `employees` (`employeeID`) ON DELETE CASCADE ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

INSERT INTO `notification` (`notifID`, `employeeID`, `message`, `is_read`, `created_at`) VALUES
(1, 1, 'Welcome to the RBAC HRIS Portal.', 0, '2026-12-15 08:00:00'),
(2, 2, 'Reminder: Operations shift starts at 09:00 AM.', 0, '2026-12-15 08:00:00'),
(3, 3, 'Finance & HR monthly review reminder.', 0, '2026-12-15 08:00:00'),
(4, 4, 'You have 2 pending leave requests in Operations.', 0, '2026-12-16 09:15:00'),
(5, 5, 'December 2026 payroll cycle is ready for review.', 0, '2026-12-16 10:00:00'),
(6, 6, 'Audit log monitoring is active for all role events.', 0, '2026-12-16 10:30:00');

CREATE TABLE `audit_logs` (
  `log_id` int(11) NOT NULL AUTO_INCREMENT,
  `timestamp_utc` varchar(40) NOT NULL,
  `actor_user_id` int(11) NOT NULL,
  `actor_role` varchar(32) NOT NULL,
  `action_type` varchar(40) NOT NULL,
  `target_user_id` int(11) DEFAULT NULL,
  `outcome` varchar(16) NOT NULL,
  `details` varchar(500) DEFAULT NULL,
  PRIMARY KEY (`log_id`),
  KEY `idx_audit_actor` (`actor_user_id`),
  KEY `idx_audit_action` (`action_type`),
  KEY `idx_audit_timestamp` (`timestamp_utc`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

COMMIT;
