variable "base_name" {
  description = "Short, lowercase base name used for every resource below."
  type        = string
  default     = "reportjobs"
}

variable "location" {
  description = "Region for most resources."
  type        = string
  default     = "eastus"
}

variable "static_web_app_location" {
  description = "Static Web Apps are only available in a handful of regions - deliberately separate from var.location."
  type        = string
  default     = "centralus"
}

variable "sql_admin_login" {
  description = "SQL admin login name."
  type        = string
  default     = "reportjobsadmin"
}

variable "sql_admin_password" {
  description = "SQL admin password - always pass via TF_VAR_sql_admin_password or -var, never committed, never given a default."
  type        = string
  sensitive   = true
}

variable "app_service_plan_sku" {
  description = "F1 (free) for Milestone 1/code deployment; bumped to B1+ once Milestone 6 moves to a custom container."
  type        = string
  default     = "F1"
}

variable "additional_slot_names" {
  description = "Extra deployment slots beyond production - empty until Milestone 4 adds [\"staging\"]."
  type        = set(string)
  default     = []
}
