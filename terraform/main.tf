terraform {
  required_version = ">= 1.5.0"

  required_providers {
    google = {
      source  = "hashicorp/google"
      version = "~> 5.0"
    }
  }
}

provider "google" {
  project = var.project_id
  region  = var.region
}

variable "project_id" {
  type    = string
  default = "rbac-hris-example"
}

variable "region" {
  type    = string
  default = "asia-southeast1"
}

resource "google_sql_database_instance" "hris_mysql" {
  name             = "rbac-hris-mysql"
  database_version = "MYSQL_8_0"
  region           = var.region

  settings {
    tier = "db-f1-micro"

    ip_configuration {
      ipv4_enabled = false
      require_ssl  = true
    }

    backup_configuration {
      enabled = true
    }
  }

  deletion_protection = true
}

resource "google_sql_database" "employee_db" {
  name     = "employee"
  instance = google_sql_database_instance.hris_mysql.name
}

resource "google_secret_manager_secret" "db_password" {
  secret_id = "rbac-hris-db-password"

  replication {
    auto {}
  }
}

resource "google_service_account" "hris_app_sa" {
  account_id   = "rbac-hris-app"
  display_name = "rbac-hris app service account"
}

resource "google_secret_manager_secret_iam_member" "db_password_accessor" {
  secret_id = google_secret_manager_secret.db_password.id
  role      = "roles/secretmanager.secretAccessor"
  member    = "serviceAccount:${google_service_account.hris_app_sa.email}"
}

resource "google_project_iam_member" "cloud_sql_client" {
  project = var.project_id
  role    = "roles/cloudsql.client"
  member  = "serviceAccount:${google_service_account.hris_app_sa.email}"
}

resource "google_logging_project_sink" "audit_log_sink" {
  name        = "rbac-hris-audit-sink"
  destination = "storage.googleapis.com/${var.project_id}-audit-archive"
  filter      = "logName:\"cloudaudit.googleapis.com\""

  unique_writer_identity = true
}
