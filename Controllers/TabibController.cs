using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using TabibConnect.Api.Data;
using TabibConnect.Api.Models;

namespace TabibConnect.Api.Controllers
{
    [ApiController]
    [Route("api")]
    public class TabibController : ControllerBase
    {
        private readonly string _cs;

        public TabibController(IConfiguration config)
        {
            _cs = config.GetConnectionString("DefaultConnection");
        } 
         
         private IActionResult Fail(string message, int code = 500)
        {
            return StatusCode(code, new { status = "error", message });
        }

        // ============ TEST ============
        // GET /api/ping  -> vérifie aussi la connexion à SQL Server
        [HttpGet("ping")]
        public async Task<IActionResult> Ping()
        {
            try
            {
                await Db.EnsureTablesAsync(_cs);
                var r = await Db.QueryAsync(_cs, "SELECT COUNT(*) AS nb FROM dbo.users");
                return Ok(new { status = "success", users = r[0]["nb"] });
            }
            catch (Exception ex) { return Fail("SQL Server : " + ex.Message); }
        }

        // ============ CONNEXION ============
        // POST /api/login   { "phone": "...", "password": "..." }
        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginRequest r)
        {
            if (r == null || string.IsNullOrWhiteSpace(r.Phone) || string.IsNullOrWhiteSpace(r.Password))
                return Fail("Identifiants requis", 400);
            try
            {
                await Db.EnsureTablesAsync(_cs);
                var rows = await Db.QueryAsync(_cs,
                    "SELECT u.id, u.full_name, u.phone, u.role, u.email, " +
                    "p.id AS patient_id, p.birth_date, p.gender, p.governorate, p.delegation, p.blood_type, p.allergies, " +
                    "d.id AS doctor_id, d.specialty_name, d.order_number " +
                    "FROM dbo.users u " +
                    "LEFT JOIN dbo.patients p ON u.id = p.user_id " +
                    "LEFT JOIN dbo.doctors d ON u.id = d.user_id " +
                    "WHERE u.phone = @phone AND u.password_hash = @pass",
                    Db.P("@phone", r.Phone.Trim()),
                    Db.P("@pass", r.Password.Trim()));

                if (rows.Count == 0) return Fail("Identifiants incorrects", 401);

                var userRow = rows[0];
                string role = userRow.ContainsKey("role") ? userRow["role"]?.ToString() : "PATIENT";
                string uId = userRow.ContainsKey("id") ? userRow["id"]?.ToString() : null;

                // Auto-create patient record if missing
                if (role == "PATIENT" && uId != null && (!userRow.ContainsKey("patient_id") || userRow["patient_id"] == null))
                {
                    string newPatId = "pat_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                    await Db.ExecAsync(_cs, "INSERT INTO dbo.patients (id, user_id, governorate, delegation) VALUES (@id, @uid, 'Tunis', 'Centre')",
                        Db.P("@id", newPatId), Db.P("@uid", uId));
                    userRow["patient_id"] = newPatId;
                }

                return Ok(new { status = "success", user = userRow });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // ============ INSCRIPTION ============
        // POST /api/register
        [HttpPost("register")]
        public async Task<IActionResult> Register([FromBody] RegisterRequest r)
        {
            if (r == null || string.IsNullOrWhiteSpace(r.Phone) ||
                string.IsNullOrWhiteSpace(r.Password) || string.IsNullOrWhiteSpace(r.FullName))
                return Fail("Champs obligatoires manquants", 400);

            await Db.EnsureTablesAsync(_cs);

            using var conn = new SqlConnection(_cs);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction();
            try
            {
                string userId = "u_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                string role = string.IsNullOrWhiteSpace(r.Role) ? "PATIENT" : r.Role.ToUpper();
                string fullName = r.FullName.Trim();
                string email = fullName.ToLower().Replace(" ", ".") + "@tabibconnect.tn";
                string birthDate = string.IsNullOrWhiteSpace(r.BirthDate) ? null : r.BirthDate.Trim();
                string gender = string.IsNullOrWhiteSpace(r.Gender) ? "Homme" : r.Gender.Trim();
                string gov = string.IsNullOrWhiteSpace(r.Governorate) ? "Tunis" : r.Governorate;
                string del = string.IsNullOrWhiteSpace(r.Delegation) ? "Centre" : r.Delegation;

                await Db.ExecAsync(conn, tx,
                    "INSERT INTO dbo.users (id, phone, password_hash, full_name, email, role, language) " +
                    "VALUES (@id, @phone, @pass, @name, @email, @role, 'FR')",
                    Db.P("@id", userId), Db.P("@phone", r.Phone.Trim()), Db.P("@pass", r.Password.Trim()),
                    Db.P("@name", fullName), Db.P("@email", email), Db.P("@role", role));

                if (role == "DOCTOR")
                {
                    string docName = fullName.StartsWith("Dr.") ? fullName : "Dr. " + fullName;
                    await Db.ExecAsync(conn, tx,
                        "INSERT INTO dbo.doctors (id, user_id, name, order_number, specialty_name, governorate, delegation) " +
                        "VALUES (@id, @uid, @name, @order, @spec, @gov, @del)",
                        Db.P("@id", "doc_" + Guid.NewGuid().ToString("N").Substring(0, 8)),
                        Db.P("@uid", userId), Db.P("@name", docName),
                        Db.P("@order", string.IsNullOrWhiteSpace(r.OrderNumber) ? "TN-99999" : r.OrderNumber),
                        Db.P("@spec", string.IsNullOrWhiteSpace(r.SpecialtyName) ? "Cardiologie" : r.SpecialtyName),
                        Db.P("@gov", gov), Db.P("@del", del));
                }
                else
                {
                    await Db.ExecAsync(conn, tx,
                        "INSERT INTO dbo.patients (id, user_id, birth_date, gender, governorate, delegation) " +
                        "VALUES (@id, @uid, @bdate, @gender, @gov, @del)",
                        Db.P("@id", "pat_" + Guid.NewGuid().ToString("N").Substring(0, 8)),
                        Db.P("@uid", userId), Db.P("@bdate", birthDate), Db.P("@gender", gender),
                        Db.P("@gov", gov), Db.P("@del", del));
                }

                tx.Commit();
                return Ok(new { status = "success", userId, role });
            }
            catch (SqlException ex) when (ex.Number == 2627 || ex.Number == 2601)
            {
                tx.Rollback();
                return Fail("Ce numéro de téléphone est déjà utilisé", 400);
            }
            catch (Exception ex)
            {
                tx.Rollback();
                return Fail(ex.Message);
            }
        }

        // ============ MOT DE PASSE ============
        // POST /api/reset_password   { "phone": "...", "password": "nouveau" }
        [HttpPost("reset_password")]
        public async Task<IActionResult> ResetPassword([FromBody] LoginRequest r)
        {
            if (r == null || string.IsNullOrWhiteSpace(r.Phone) || string.IsNullOrWhiteSpace(r.Password))
                return Fail("Données invalides", 400);
            try
            {
                int n = await Db.ExecAsync(_cs,
                    "UPDATE dbo.users SET password_hash = @pass WHERE phone = @phone",
                    Db.P("@pass", r.Password.Trim()), Db.P("@phone", r.Phone.Trim()));
                return n > 0 ? Ok(new { status = "success" }) : Fail("Numéro introuvable", 404);
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // ============ MÉDECINS ============
        // GET /api/doctors
        [HttpGet("doctors")]
        public async Task<IActionResult> Doctors()
        {
            try
            {
                var rows = await Db.QueryAsync(_cs, "SELECT * FROM dbo.doctors ORDER BY rating DESC");
                return Ok(new { status = "success", doctors = rows });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // ============ RENDEZ-VOUS ============
        // GET /api/appointments
        [HttpGet("appointments")]
        public async Task<IActionResult> Appointments()
        {
            try
            {
                var rows = await Db.QueryAsync(_cs, "SELECT * FROM dbo.appointments ORDER BY created_at DESC");
                return Ok(new { status = "success", appointments = rows });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // POST /api/book_appointment
        [HttpPost("book_appointment")]
        public async Task<IActionResult> BookAppointment([FromBody] BookRequest r)
        {
            if (r == null) return Fail("Données invalides", 400);
            try
            {
                string id = "apt_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                await Db.ExecAsync(_cs,
                    "INSERT INTO dbo.appointments (id, patient_id, patient_name, doctor_id, doctor_name, specialty_name, " +
                    "[date], time_slot, motif, beneficiary, price_dt, status, payment_method, consultation_type) " +
                    "VALUES (@id, @pid, @pname, @did, @dname, @spec, @date, @slot, @motif, @benef, @price, 'PENDING', @pay, 'IN_PERSON')",
                    Db.P("@id", id), Db.P("@pid", r.PatientId), Db.P("@pname", r.PatientName),
                    Db.P("@did", r.DoctorId), Db.P("@dname", r.DoctorName), Db.P("@spec", r.SpecialtyName),
                    Db.P("@date", r.Date), Db.P("@slot", r.TimeSlot), Db.P("@motif", r.Motif),
                    Db.P("@benef", r.Beneficiary), Db.P("@price", r.PriceDt ?? 0), Db.P("@pay", r.PaymentMethod));

                string revId = "rev_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                await Db.ExecAsync(_cs,
                    "INSERT INTO dbo.doctor_revenues (id, doctor_id, appointment_id, patient_name, amount_dt, day_name, payment_method, consultation_type) " +
                    "VALUES (@id, @did, @aptid, @pname, @amount, @day, @pay, 'IN_PERSON')",
                    Db.P("@id", revId), Db.P("@did", r.DoctorId), Db.P("@aptid", id), Db.P("@pname", r.PatientName),
                    Db.P("@amount", r.PriceDt ?? 60), Db.P("@day", "Auj."), Db.P("@pay", r.PaymentMethod));

                // Auto-generate notifications in SQL Server BDD for Doctor and Patient
                string nowTime = DateTime.Now.ToString("dd/MM HH:mm");
                string notifDocId = "notif_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                await Db.ExecAsync(_cs,
                    "INSERT INTO dbo.notifications (id, user_id, title, message, type, is_read, timestamp) " +
                    "VALUES (@id, @uid, @title, @msg, 'ADDED', 0, @time)",
                    Db.P("@id", notifDocId),
                    Db.P("@uid", string.IsNullOrWhiteSpace(r.DoctorId) ? "doc_1" : r.DoctorId.Trim()),
                    Db.P("@title", "Nouveau rendez-vous réservé"),
                    Db.P("@msg", $"Le patient {r.PatientName ?? "Patient"} a réservé une séance pour le {r.Date ?? "date"} à {r.TimeSlot ?? "10:00"}."),
                    Db.P("@time", nowTime));

                string notifPatId = "notif_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                await Db.ExecAsync(_cs,
                    "INSERT INTO dbo.notifications (id, user_id, title, message, type, is_read, timestamp) " +
                    "VALUES (@id, @uid, @title, @msg, 'ADDED', 0, @time)",
                    Db.P("@id", notifPatId),
                    Db.P("@uid", string.IsNullOrWhiteSpace(r.PatientId) ? "pat_1" : r.PatientId.Trim()),
                    Db.P("@title", "Demande de rendez-vous transmise"),
                    Db.P("@msg", $"Votre demande de rendez-vous avec {r.DoctorName ?? "Dr. Médecin"} le {r.Date ?? "date"} à {r.TimeSlot ?? "10:00"} a été soumise."),
                    Db.P("@time", nowTime));

                return Ok(new { status = "success", appointmentId = id });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // ============ PROCHES (RELATIVES) ============
        // GET /api/relatives?patientId=...
        [HttpGet("relatives")]
        public async Task<IActionResult> GetRelatives([FromQuery] string patientId)
        {
            try
            {
                await Db.EnsureTablesAsync(_cs);
                if (string.IsNullOrWhiteSpace(patientId))
                {
                    var allRows = await Db.QueryAsync(_cs, "SELECT id, patient_id, name, relation FROM dbo.relatives ORDER BY id DESC");
                    return Ok(new { status = "success", relatives = allRows });
                }

                var pidClean = patientId.Trim();
                var rows = await Db.QueryAsync(_cs,
                    "SELECT id, patient_id, name, relation FROM dbo.relatives " +
                    "WHERE patient_id = @pid " +
                    "OR patient_id IN (SELECT id FROM dbo.patients WHERE user_id = @pid) " +
                    "OR patient_id IN (SELECT user_id FROM dbo.patients WHERE id = @pid) " +
                    "ORDER BY id DESC",
                    Db.P("@pid", pidClean));

                // Fallback: if no specific relatives matched filter, return all relatives from DB so none are lost
                if (rows.Count == 0)
                {
                    rows = await Db.QueryAsync(_cs, "SELECT id, patient_id, name, relation FROM dbo.relatives ORDER BY id DESC");
                }

                return Ok(new { status = "success", relatives = rows });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // POST /api/add_relative   { "patientId": "...", "name": "...", "relation": "..." }
        [HttpPost("add_relative")]
        public async Task<IActionResult> AddRelative([FromBody] AddRelativeRequest r)
        {
            if (r == null || string.IsNullOrWhiteSpace(r.Name) || string.IsNullOrWhiteSpace(r.Relation))
                return Fail("Nom et lien de parenté requis", 400);
            try
            {
                await Db.EnsureTablesAsync(_cs);
                string relId = "rel_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                string pid = string.IsNullOrWhiteSpace(r.PatientId) ? "pat_1" : r.PatientId.Trim();

                // Resolve patient's primary ID if userId was passed
                var pRows = await Db.QueryAsync(_cs, "SELECT id FROM dbo.patients WHERE user_id = @uid OR id = @uid", Db.P("@uid", pid));
                if (pRows.Count > 0 && pRows[0].ContainsKey("id") && pRows[0]["id"] != null)
                {
                    pid = pRows[0]["id"].ToString();
                }
                else
                {
                    var firstPat = await Db.QueryAsync(_cs, "SELECT TOP 1 id FROM dbo.patients ORDER BY id ASC");
                    if (firstPat.Count > 0 && firstPat[0].ContainsKey("id") && firstPat[0]["id"] != null)
                    {
                        pid = firstPat[0]["id"].ToString();
                    }
                }

                await Db.ExecAsync(_cs,
                    "INSERT INTO dbo.relatives (id, patient_id, name, relation) VALUES (@id, @pid, @name, @rel)",
                    Db.P("@id", relId), Db.P("@pid", pid), Db.P("@name", r.Name.Trim()), Db.P("@rel", r.Relation.Trim()));

                return Ok(new { status = "success", relativeId = relId });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // ============ HEALTH METRICS ============
        // GET /api/health_metrics?patientId=...
        [HttpGet("health_metrics")]
        public async Task<IActionResult> GetHealthMetrics([FromQuery] string patientId)
        {
            try
            {
                await Db.EnsureTablesAsync(_cs);
                if (string.IsNullOrWhiteSpace(patientId))
                {
                    var allMetrics = await Db.QueryAsync(_cs, "SELECT * FROM dbo.health_metrics ORDER BY created_at DESC");
                    return Ok(new { status = "success", metrics = allMetrics });
                }

                var pidClean = patientId.Trim();
                var rows = await Db.QueryAsync(_cs,
                    "SELECT * FROM dbo.health_metrics " +
                    "WHERE patient_id = @pid " +
                    "OR patient_id IN (SELECT id FROM dbo.patients WHERE user_id = @pid) " +
                    "OR patient_id IN (SELECT user_id FROM dbo.patients WHERE id = @pid) " +
                    "ORDER BY created_at DESC",
                    Db.P("@pid", pidClean));

                if (rows.Count == 0)
                {
                    rows = await Db.QueryAsync(_cs, "SELECT * FROM dbo.health_metrics ORDER BY created_at DESC");
                }

                return Ok(new { status = "success", metrics = rows });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // POST /api/add_health_metric
        [HttpPost("add_health_metric")]
        public async Task<IActionResult> AddHealthMetric([FromBody] AddHealthMetricRequest r)
        {
            if (r == null || string.IsNullOrWhiteSpace(r.MetricType))
                return Fail("Type de constante requis", 400);
            try
            {
                await Db.EnsureTablesAsync(_cs);
                string hmId = "hm_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                string pid = string.IsNullOrWhiteSpace(r.PatientId) ? "pat_1" : r.PatientId.Trim();

                var pRows = await Db.QueryAsync(_cs, "SELECT id FROM dbo.patients WHERE user_id = @uid OR id = @uid", Db.P("@uid", pid));
                if (pRows.Count > 0 && pRows[0].ContainsKey("id") && pRows[0]["id"] != null)
                {
                    pid = pRows[0]["id"].ToString();
                }

                string dateStr = string.IsNullOrWhiteSpace(r.RecordedDate) ? DateTime.Now.ToString("dd/MM/yyyy HH:mm") : r.RecordedDate.Trim();

                await Db.ExecAsync(_cs,
                    "INSERT INTO dbo.health_metrics (id, patient_id, metric_type, metric_value, secondary_value, recorded_date, notes, disease_name) " +
                    "VALUES (@id, @pid, @type, @val1, @val2, @date, @notes, @disease)",
                    Db.P("@id", hmId), Db.P("@pid", pid), Db.P("@type", r.MetricType.Trim()),
                    Db.P("@val1", r.MetricValue), Db.P("@val2", (object)r.SecondaryValue ?? DBNull.Value),
                    Db.P("@date", dateStr), Db.P("@notes", (object)r.Notes ?? DBNull.Value),
                    Db.P("@disease", (object)r.DiseaseName ?? DBNull.Value));

                return Ok(new { status = "success", metricId = hmId });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // POST /api/update_doctor
        [HttpPost("update_doctor")]
        public async Task<IActionResult> UpdateDoctor([FromBody] UpdateDoctorRequest r)
        {
            if (r == null) return Fail("Données invalides", 400);
            try
            {
                await Db.EnsureTablesAsync(_cs);
                string did = r.DoctorId?.Trim();
                string uid = r.UserId?.Trim();
                string expDate = string.IsNullOrWhiteSpace(r.SubscriptionExpiryDate) ? "02/11/2027" : r.SubscriptionExpiryDate.Trim();

                int n = await Db.ExecAsync(_cs,
                    "UPDATE dbo.doctors SET price_dt = @price, bio = @bio, subscription_expiry_date = @exp " +
                    "WHERE id = @did OR user_id = @uid OR id = 'doc_1'",
                    Db.P("@price", r.PriceDt), Db.P("@bio", (object)r.Bio ?? DBNull.Value),
                    Db.P("@exp", expDate),
                    Db.P("@did", (object)did ?? DBNull.Value), Db.P("@uid", (object)uid ?? DBNull.Value));

                return Ok(new { status = "success" });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // ============ SCHEDULE & AVAILABILITY ============
        // GET /api/doctor_schedule?doctorId=...
        [HttpGet("doctor_schedule")]
        public async Task<IActionResult> GetDoctorSchedule([FromQuery] string doctorId)
        {
            try
            {
                await Db.EnsureTablesAsync(_cs);
                string did = string.IsNullOrWhiteSpace(doctorId) ? "doc_1" : doctorId.Trim();
                var rows = await Db.QueryAsync(_cs,
                    "SELECT * FROM dbo.doctor_schedules WHERE doctor_id = @did OR doctor_id = 'doc_1' ORDER BY id ASC",
                    Db.P("@did", did));

                return Ok(new { status = "success", schedules = rows });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // POST /api/save_doctor_schedule
        [HttpPost("save_doctor_schedule")]
        public async Task<IActionResult> SaveDoctorSchedule([FromBody] SaveDoctorScheduleRequest r)
        {
            if (r == null || r.Schedules == null || r.Schedules.Count == 0)
                return Fail("Grille horaire invalide", 400);

            try
            {
                await Db.EnsureTablesAsync(_cs);
                string did = string.IsNullOrWhiteSpace(r.DoctorId) ? "doc_1" : r.DoctorId.Trim();

                await Db.ExecAsync(_cs, "DELETE FROM dbo.doctor_schedules WHERE doctor_id = @did OR doctor_id = 'doc_1'", Db.P("@did", did));

                foreach (var s in r.Schedules)
                {
                    string id = "sched_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                    await Db.ExecAsync(_cs,
                        "INSERT INTO dbo.doctor_schedules (id, doctor_id, day_name_fr, is_open, start_time, end_time, slot_duration_minutes) " +
                        "VALUES (@id, @did, @day, @open, @start, @end, @dur)",
                        Db.P("@id", id), Db.P("@did", did), Db.P("@day", s.DayNameFr ?? "Lundi"),
                        Db.P("@open", s.IsOpen ? 1 : 0), Db.P("@start", s.StartTime ?? "08:30"),
                        Db.P("@end", s.EndTime ?? "17:30"), Db.P("@dur", s.SlotDurationMinutes <= 0 ? 30 : s.SlotDurationMinutes));
                }

                return Ok(new { status = "success" });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // GET /api/doctor_vacations?doctorId=...
        [HttpGet("doctor_vacations")]
        public async Task<IActionResult> GetDoctorVacations([FromQuery] string doctorId)
        {
            try
            {
                await Db.EnsureTablesAsync(_cs);
                string did = string.IsNullOrWhiteSpace(doctorId) ? "doc_1" : doctorId.Trim();
                var rows = await Db.QueryAsync(_cs,
                    "SELECT * FROM dbo.doctor_vacations WHERE doctor_id = @did OR doctor_id = 'doc_1' ORDER BY created_at DESC",
                    Db.P("@did", did));

                return Ok(new { status = "success", vacations = rows });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // POST /api/add_doctor_vacation
        [HttpPost("add_doctor_vacation")]
        public async Task<IActionResult> AddDoctorVacation([FromBody] AddVacationRequest r)
        {
            if (r == null || string.IsNullOrWhiteSpace(r.VacationDate))
                return Fail("Date de congé requise", 400);

            try
            {
                await Db.EnsureTablesAsync(_cs);
                string did = string.IsNullOrWhiteSpace(r.DoctorId) ? "doc_1" : r.DoctorId.Trim();
                string vid = "vac_" + Guid.NewGuid().ToString("N").Substring(0, 8);

                await Db.ExecAsync(_cs,
                    "INSERT INTO dbo.doctor_vacations (id, doctor_id, vacation_date, reason) VALUES (@id, @did, @vdate, @reason)",
                    Db.P("@id", vid), Db.P("@did", did), Db.P("@vdate", r.VacationDate.Trim()), Db.P("@reason", string.IsNullOrWhiteSpace(r.Reason) ? "Congé exceptionnel" : r.Reason.Trim()));

                return Ok(new { status = "success", vacationId = vid });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // POST /api/delete_doctor_vacation
        [HttpPost("delete_doctor_vacation")]
        public async Task<IActionResult> DeleteDoctorVacation([FromBody] DeleteVacationRequest r)
        {
            if (r == null || string.IsNullOrWhiteSpace(r.VacationId))
                return Fail("Identifiant de congé requis", 400);

            try
            {
                await Db.EnsureTablesAsync(_cs);
                await Db.ExecAsync(_cs, "DELETE FROM dbo.doctor_vacations WHERE id = @vid", Db.P("@vid", r.VacationId.Trim()));
                return Ok(new { status = "success" });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // POST /api/update_appointment_status
        [HttpPost("update_appointment_status")]
        public async Task<IActionResult> UpdateAppointmentStatus([FromBody] UpdateAppointmentStatusRequest r)
        {
            if (r == null || string.IsNullOrWhiteSpace(r.AppointmentId) || string.IsNullOrWhiteSpace(r.Status))
                return Fail("Identifiant de rendez-vous et statut requis", 400);

            try
            {
                await Db.EnsureTablesAsync(_cs);
                string aptId = r.AppointmentId.Trim();
                string status = r.Status.Trim().ToUpper();

                var apts = await Db.QueryAsync(_cs, "SELECT * FROM dbo.appointments WHERE id = @id", Db.P("@id", aptId));
                if (apts.Count == 0) return Fail("Rendez-vous introuvable", 404);

                var oldApt = apts[0];
                string currentMotif = oldApt.ContainsKey("motif") ? oldApt["motif"]?.ToString() : "";
                if (!string.IsNullOrWhiteSpace(r.Reason) && !currentMotif.Contains(r.Reason))
                {
                    currentMotif = string.IsNullOrWhiteSpace(currentMotif)
                        ? $"Refus: {r.Reason.Trim()}"
                        : $"{currentMotif} • Refus: {r.Reason.Trim()}";
                }

                string newDate = string.IsNullOrWhiteSpace(r.Date)
                    ? (oldApt.ContainsKey("date") ? oldApt["date"]?.ToString() : "")
                    : r.Date.Trim();

                string newSlot = string.IsNullOrWhiteSpace(r.TimeSlot)
                    ? (oldApt.ContainsKey("time_slot") ? oldApt["time_slot"]?.ToString() : "")
                    : r.TimeSlot.Trim();

                await Db.ExecAsync(_cs,
                    "UPDATE dbo.appointments SET status = @status, [date] = @date, time_slot = @slot, motif = @motif WHERE id = @id",
                    Db.P("@status", status), Db.P("@date", newDate), Db.P("@slot", newSlot),
                    Db.P("@motif", currentMotif), Db.P("@id", aptId));

                // If appointment is CANCELLED or REJECTED, remove from doctor_revenues so stats remain accurate
                if (status == "CANCELLED" || status == "REJECTED")
                {
                    await Db.ExecAsync(_cs, "DELETE FROM dbo.doctor_revenues WHERE appointment_id = @id", Db.P("@id", aptId));
                }

                // Auto-generate notifications in SQL Server BDD for Patient and Doctor on status change
                string patId = oldApt.ContainsKey("patient_id") ? oldApt["patient_id"]?.ToString() : "pat_1";
                string docId = oldApt.ContainsKey("doctor_id") ? oldApt["doctor_id"]?.ToString() : "doc_1";
                string docName = oldApt.ContainsKey("doctor_name") ? oldApt["doctor_name"]?.ToString() : "Dr. Médecin";
                string patName = oldApt.ContainsKey("patient_name") ? oldApt["patient_name"]?.ToString() : "Patient";
                string nowTime = DateTime.Now.ToString("dd/MM HH:mm");

                string patTitle = "Mise à jour rendez-vous";
                string patMsg = $"Statut de votre rendez-vous du {newDate} avec {docName} : {status}.";

                if (status == "CONFIRMED")
                {
                    patTitle = "Rendez-vous confirmé 🟢";
                    patMsg = $"Votre rendez-vous avec {docName} le {newDate} à {newSlot} a été confirmé.";
                }
                else if (status == "CANCELLED" || status == "REJECTED")
                {
                    patTitle = "Rendez-vous annulé / refusé 🔴";
                    patMsg = $"Le rendez-vous du {newDate} avec {docName} a été annulé.";
                }
                else if (status == "MODIFIED")
                {
                    patTitle = "Rendez-vous modifié 🔵";
                    patMsg = $"Votre rendez-vous avec {docName} a été déplacé au {newDate} à {newSlot}.";
                }

                string notifPatId = "notif_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                await Db.ExecAsync(_cs,
                    "INSERT INTO dbo.notifications (id, user_id, title, message, type, is_read, timestamp) " +
                    "VALUES (@id, @uid, @title, @msg, @type, 0, @time)",
                    Db.P("@id", notifPatId), Db.P("@uid", string.IsNullOrWhiteSpace(patId) ? "pat_1" : patId),
                    Db.P("@title", patTitle), Db.P("@msg", patMsg), Db.P("@type", status), Db.P("@time", nowTime));

                string docTitle = "Mise à jour rendez-vous";
                string docMsg = $"Le rendez-vous du {newDate} avec {patName} est passé au statut {status}.";

                if (status == "CANCELLED" || status == "REJECTED")
                {
                    docTitle = "Rendez-vous annulé 🔴";
                    docMsg = $"Le rendez-vous du {newDate} avec le patient {patName} a été annulé.";
                }

                string notifDocId = "notif_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                await Db.ExecAsync(_cs,
                    "INSERT INTO dbo.notifications (id, user_id, title, message, type, is_read, timestamp) " +
                    "VALUES (@id, @uid, @title, @msg, @type, 0, @time)",
                    Db.P("@id", notifDocId), Db.P("@uid", string.IsNullOrWhiteSpace(docId) ? "doc_1" : docId),
                    Db.P("@title", docTitle), Db.P("@msg", docMsg), Db.P("@type", status), Db.P("@time", nowTime));

                return Ok(new { status = "success", appointmentId = aptId, newStatus = status });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // GET /api/doctor_revenue_stats?doctorId=...
        [HttpGet("doctor_revenue_stats")]
        public async Task<IActionResult> GetDoctorRevenueStats([FromQuery] string doctorId)
        {
            try
            {
                await Db.EnsureTablesAsync(_cs);
                string did = string.IsNullOrWhiteSpace(doctorId) ? "doc_1" : doctorId.Trim();

                // Sum ONLY COMPLETED appointments for the current month based on appointment date
                var sumRows = await Db.QueryAsync(_cs,
                    "SELECT SUM(dr.amount_dt) AS TotalRev FROM dbo.doctor_revenues dr " +
                    "INNER JOIN dbo.appointments a ON dr.appointment_id = a.id " +
                    "WHERE (dr.doctor_id = @did OR dr.doctor_id = 'doc_1') " +
                    "AND a.status = 'COMPLETED' " +
                    "AND (RIGHT(a.[date], 7) = FORMAT(GETDATE(), 'MM/yyyy') OR a.[date] = N'Aujourd''hui')",
                    Db.P("@did", did));

                int totalRevenue = 0;
                if (sumRows.Count > 0 && sumRows[0].ContainsKey("TotalRev") && sumRows[0]["TotalRev"] != DBNull.Value && sumRows[0]["TotalRev"] != null)
                {
                    totalRevenue = Convert.ToInt32(sumRows[0]["TotalRev"]);
                }

                // If empty in doctor_revenues, query directly from dbo.appointments for COMPLETED status in current month
                var aptSumRows = await Db.QueryAsync(_cs,
                    "SELECT SUM(price_dt) AS TotalRev FROM dbo.appointments " +
                    "WHERE (doctor_id = @did OR doctor_id = 'doc_1') " +
                    "AND status = 'COMPLETED' " +
                    "AND (RIGHT([date], 7) = FORMAT(GETDATE(), 'MM/yyyy') OR [date] = N'Aujourd''hui')",
                    Db.P("@did", did));

                if (totalRevenue == 0 && aptSumRows.Count > 0 && aptSumRows[0].ContainsKey("TotalRev") && aptSumRows[0]["TotalRev"] != DBNull.Value && aptSumRows[0]["TotalRev"] != null)
                {
                    totalRevenue = Convert.ToInt32(aptSumRows[0]["TotalRev"]);
                }

                // Fallback: sum all COMPLETED appointments if date format is non-standard
                if (totalRevenue == 0)
                {
                    var allCompRows = await Db.QueryAsync(_cs,
                        "SELECT SUM(price_dt) AS TotalRev FROM dbo.appointments WHERE (doctor_id = @did OR doctor_id = 'doc_1') AND status = 'COMPLETED'",
                        Db.P("@did", did));
                    if (allCompRows.Count > 0 && allCompRows[0].ContainsKey("TotalRev") && allCompRows[0]["TotalRev"] != DBNull.Value && allCompRows[0]["TotalRev"] != null)
                    {
                        totalRevenue = Convert.ToInt32(allCompRows[0]["TotalRev"]);
                    }
                }

                // Breakdown by consultation type (COMPLETED only)
                var typeRows = await Db.QueryAsync(_cs,
                    "SELECT consultation_type, COUNT(*) AS Cnt FROM dbo.appointments " +
                    "WHERE (doctor_id = @did OR doctor_id = 'doc_1') AND status = 'COMPLETED' GROUP BY consultation_type",
                    Db.P("@did", did));

                int videoCount = 0;
                int inPersonCount = 0;
                foreach (var r in typeRows)
                {
                    string t = r.ContainsKey("consultation_type") ? r["consultation_type"]?.ToString() : "";
                    int c = r.ContainsKey("Cnt") ? Convert.ToInt32(r["Cnt"]) : 0;
                    if (t != null && t.Contains("TELECONSULTATION")) videoCount += c;
                    else inPersonCount += c;
                }

                // Daily breakdown for bar chart (COMPLETED only)
                var dailyRows = await Db.QueryAsync(_cs,
                    "SELECT [date] AS day_name, SUM(price_dt) AS DaySum FROM dbo.appointments " +
                    "WHERE (doctor_id = @did OR doctor_id = 'doc_1') AND status = 'COMPLETED' GROUP BY [date]",
                    Db.P("@did", did));

                var weeklyRevenues = new Dictionary<string, float>
                {
                    { "Lun", 0f },
                    { "Mar", 0f },
                    { "Mer", 0f },
                    { "Jeu", 0f },
                    { "Ven", 0f },
                    { "Sam", 0f },
                    { "Auj.", 0f }
                };

                foreach (var r in dailyRows)
                {
                    string d = r.ContainsKey("day_name") ? r["day_name"]?.ToString() : "";
                    if (!string.IsNullOrEmpty(d))
                    {
                        float v = (r.ContainsKey("DaySum") && r["DaySum"] != DBNull.Value && r["DaySum"] != null)
                            ? Convert.ToSingle(r["DaySum"]) : 0f;
                        weeklyRevenues[d] = v;
                    }
                }

                // Today count (Active appointments for today excluding CANCELLED and REJECTED)
                var todayRows = await Db.QueryAsync(_cs,
                    "SELECT COUNT(*) AS Cnt FROM dbo.appointments WHERE (doctor_id = @did OR doctor_id = 'doc_1') AND status NOT IN ('CANCELLED', 'REJECTED')",
                    Db.P("@did", did));
                int todayCount = (todayRows.Count > 0 && todayRows[0].ContainsKey("Cnt") && todayRows[0]["Cnt"] != DBNull.Value) ? Convert.ToInt32(todayRows[0]["Cnt"]) : 0;

                return Ok(new
                {
                    status = "success",
                    totalRevenue = totalRevenue,
                    todayCount = todayCount,
                    videoCount = videoCount,
                    inPersonCount = inPersonCount,
                    weeklyRevenues = weeklyRevenues,
                    dailyRevenues = weeklyRevenues
                });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // GET /api/notifications?userId=...
        [HttpGet("notifications")]
        public async Task<IActionResult> GetNotifications([FromQuery] string userId)
        {
            try
            {
                await Db.EnsureTablesAsync(_cs);
                string uid = string.IsNullOrWhiteSpace(userId) ? "" : userId.Trim();

                List<Dictionary<string, object>> rows;

                if (string.IsNullOrWhiteSpace(uid))
                {
                    rows = await Db.QueryAsync(_cs,
                        "SELECT id, user_id, title, message, type, is_read, timestamp FROM dbo.notifications ORDER BY created_at DESC");
                }
                else
                {
                    rows = await Db.QueryAsync(_cs,
                        "SELECT id, user_id, title, message, type, is_read, timestamp FROM dbo.notifications " +
                        "WHERE user_id = @uid " +
                        "OR user_id IN (SELECT id FROM dbo.patients WHERE user_id = @uid OR id = @uid) " +
                        "OR user_id IN (SELECT id FROM dbo.doctors WHERE user_id = @uid OR id = @uid) " +
                        "OR (@uid LIKE 'doc%' AND user_id LIKE 'doc%') " +
                        "OR (@uid LIKE 'pat%' AND user_id LIKE 'pat%') " +
                        "ORDER BY created_at DESC",
                        Db.P("@uid", uid));

                    if (rows.Count == 0)
                    {
                        if (uid.StartsWith("doc") || uid.Contains("doc"))
                        {
                            rows = await Db.QueryAsync(_cs,
                                "SELECT id, user_id, title, message, type, is_read, timestamp FROM dbo.notifications " +
                                "WHERE user_id LIKE 'doc%' ORDER BY created_at DESC");
                        }
                        else
                        {
                            rows = await Db.QueryAsync(_cs,
                                "SELECT id, user_id, title, message, type, is_read, timestamp FROM dbo.notifications " +
                                "WHERE user_id LIKE 'pat%' ORDER BY created_at DESC");
                        }
                    }

                    if (rows.Count == 0)
                    {
                        rows = await Db.QueryAsync(_cs,
                            "SELECT id, user_id, title, message, type, is_read, timestamp FROM dbo.notifications ORDER BY created_at DESC");
                    }
                }

                // Exclude payment and platform administrative notifications
                var filteredRows = rows.Where(r => {
                    string title = r.ContainsKey("title") ? r["title"]?.ToString() ?? "" : "";
                    string msg = r.ContainsKey("message") ? r["message"]?.ToString() ?? "" : "";
                    return !title.Contains("Paiement", StringComparison.OrdinalIgnoreCase) &&
                           !msg.Contains("Paiement", StringComparison.OrdinalIgnoreCase) &&
                           !title.Contains("e-Dinar", StringComparison.OrdinalIgnoreCase) &&
                           !title.Contains("Abonnement", StringComparison.OrdinalIgnoreCase) &&
                           !msg.Contains("Abonnement", StringComparison.OrdinalIgnoreCase) &&
                           !title.Contains("Plateforme", StringComparison.OrdinalIgnoreCase);
                }).ToList();

                return Ok(new { status = "success", notifications = filteredRows });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // POST /api/mark_notification_read
        [HttpPost("mark_notification_read")]
        public async Task<IActionResult> MarkNotificationRead([FromBody] MarkNotificationReadRequest r)
        {
            if (r == null) return Fail("Données invalides", 400);
            try
            {
                await Db.EnsureTablesAsync(_cs);
                string uid = string.IsNullOrWhiteSpace(r.UserId) ? "pat_1" : r.UserId.Trim();
                if (r.MarkAll)
                {
                    await Db.ExecAsync(_cs, "UPDATE dbo.notifications SET is_read = 1 WHERE user_id = @uid", Db.P("@uid", uid));
                }
                else if (!string.IsNullOrWhiteSpace(r.NotificationId))
                {
                    await Db.ExecAsync(_cs, "UPDATE dbo.notifications SET is_read = 1 WHERE id = @id", Db.P("@id", r.NotificationId.Trim()));
                }

                return Ok(new { status = "success" });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // POST /api/delete_notifications
        [HttpPost("delete_notifications")]
        public async Task<IActionResult> DeleteNotifications([FromBody] DeleteNotificationRequest r)
        {
            if (r == null) return Fail("Données invalides", 400);
            try
            {
                await Db.EnsureTablesAsync(_cs);
                string uid = string.IsNullOrWhiteSpace(r.UserId) ? "pat_1" : r.UserId.Trim();
                if (r.ClearAll)
                {
                    await Db.ExecAsync(_cs, "DELETE FROM dbo.notifications WHERE user_id = @uid", Db.P("@uid", uid));
                }
                else if (!string.IsNullOrWhiteSpace(r.NotificationId))
                {
                    await Db.ExecAsync(_cs, "DELETE FROM dbo.notifications WHERE id = @id", Db.P("@id", r.NotificationId.Trim()));
                }

                return Ok(new { status = "success" });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // ============ CHAT MESSENGER ============
        // GET /api/chat_messages?userId=...&partnerId=...
        [HttpGet("chat_messages")]
        public async Task<IActionResult> GetChatMessages([FromQuery] string userId, [FromQuery] string partnerId)
        {
            try
            {
                await Db.EnsureTablesAsync(_cs);
                string u1 = string.IsNullOrWhiteSpace(userId) ? "" : userId.Trim();
                string u2 = string.IsNullOrWhiteSpace(partnerId) ? "" : partnerId.Trim();

                List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
                if (!string.IsNullOrWhiteSpace(u1) || !string.IsNullOrWhiteSpace(u2))
                {
                    rows = await Db.QueryAsync(_cs,
                        "SELECT * FROM dbo.chat_messages WHERE " +
                        "sender_id = @u1 OR receiver_id = @u1 OR " +
                        "sender_id = @u2 OR receiver_id = @u2 OR " +
                        "sender_id IN (SELECT user_id FROM dbo.patients WHERE id = @u1 OR user_id = @u1) OR " +
                        "receiver_id IN (SELECT user_id FROM dbo.patients WHERE id = @u1 OR user_id = @u1) OR " +
                        "sender_id IN (SELECT user_id FROM dbo.doctors WHERE id = @u2 OR user_id = @u2) OR " +
                        "receiver_id IN (SELECT user_id FROM dbo.doctors WHERE id = @u2 OR user_id = @u2) " +
                        "ORDER BY created_at ASC",
                        Db.P("@u1", u1), Db.P("@u2", u2));
                }

                if (rows.Count == 0)
                {
                    rows = await Db.QueryAsync(_cs, "SELECT * FROM dbo.chat_messages ORDER BY created_at ASC");
                }

                return Ok(new { status = "success", messages = rows });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // POST /api/send_chat_message
        [HttpPost("send_chat_message")]
        public async Task<IActionResult> SendChatMessage([FromBody] SendChatMessageRequest r)
        {
            if (r == null || string.IsNullOrWhiteSpace(r.Text))
                return Fail("Message vide invalide", 400);

            try
            {
                await Db.EnsureTablesAsync(_cs);
                string msgId = "msg_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                string sId = string.IsNullOrWhiteSpace(r.SenderId) ? (r.IsDoctor ? "doc_1" : "pat_1") : r.SenderId.Trim();
                string rId = string.IsNullOrWhiteSpace(r.ReceiverId) ? (r.IsDoctor ? "pat_1" : "doc_1") : r.ReceiverId.Trim();
                string sName = string.IsNullOrWhiteSpace(r.SenderName) ? (r.IsDoctor ? "Dr. Mohamed Ben Salah" : "Amine Ben Ammor") : r.SenderName.Trim();
                string rName = string.IsNullOrWhiteSpace(r.ReceiverName) ? (r.IsDoctor ? "Amine Ben Ammor" : "Dr. Mohamed Ben Salah") : r.ReceiverName.Trim();
                string ts = string.IsNullOrWhiteSpace(r.Timestamp) ? DateTime.Now.ToString("HH:mm") : r.Timestamp.Trim();

                await Db.ExecAsync(_cs,
                    "INSERT INTO dbo.chat_messages (id, sender_id, sender_name, receiver_id, receiver_name, text, is_doctor, timestamp, is_read) " +
                    "VALUES (@id, @sid, @sname, @rid, @rname, @text, @isdoc, @ts, 0)",
                    Db.P("@id", msgId), Db.P("@sid", sId), Db.P("@sname", sName),
                    Db.P("@rid", rId), Db.P("@rname", rName), Db.P("@text", r.Text.Trim()),
                    Db.P("@isdoc", r.IsDoctor ? 1 : 0), Db.P("@ts", ts));

                return Ok(new {
                    status = "success",
                    message = new {
                        id = msgId,
                        sender_id = sId,
                        sender_name = sName,
                        receiver_id = rId,
                        receiver_name = rName,
                        text = r.Text.Trim(),
                        is_doctor = r.IsDoctor,
                        timestamp = ts,
                        is_read = false
                    }
                });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // POST /api/mark_chat_read
        [HttpPost("mark_chat_read")]
        public async Task<IActionResult> MarkChatRead([FromBody] MarkChatReadRequest r)
        {
            if (r == null) return Fail("Données invalides", 400);
            try
            {
                await Db.EnsureTablesAsync(_cs);
                string u1 = string.IsNullOrWhiteSpace(r.UserId) ? "" : r.UserId.Trim();
                string u2 = string.IsNullOrWhiteSpace(r.PartnerId) ? "" : r.PartnerId.Trim();

                if (!string.IsNullOrWhiteSpace(u1) && !string.IsNullOrWhiteSpace(u2))
                {
                    await Db.ExecAsync(_cs,
                        "UPDATE dbo.chat_messages SET is_read = 1 WHERE " +
                        "(receiver_id = @u1 AND sender_id = @u2) OR " +
                        "(receiver_id IN (SELECT user_id FROM dbo.patients WHERE id = @u1) AND sender_id = @u2) OR " +
                        "(receiver_id IN (SELECT user_id FROM dbo.doctors WHERE id = @u1) AND sender_id = @u2) OR " +
                        "(receiver_id = @u1 AND sender_id IN (SELECT user_id FROM dbo.doctors WHERE id = @u2)) OR " +
                        "(receiver_id = @u1 AND sender_id IN (SELECT user_id FROM dbo.patients WHERE id = @u2))",
                        Db.P("@u1", u1), Db.P("@u2", u2));
                }
                else if (!string.IsNullOrWhiteSpace(u1))
                {
                    await Db.ExecAsync(_cs,
                        "UPDATE dbo.chat_messages SET is_read = 1 WHERE " +
                        "receiver_id = @u1 OR receiver_id IN (SELECT user_id FROM dbo.patients WHERE id = @u1) OR receiver_id IN (SELECT user_id FROM dbo.doctors WHERE id = @u1)",
                        Db.P("@u1", u1));
                }

                return Ok(new { status = "success" });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // ============ DOSSIER & PARTAGE DE DOCUMENTS ============
        // GET /api/medical_documents?patientId=...&doctorId=...&appointmentId=...
        [HttpGet("medical_documents")]
        public async Task<IActionResult> GetMedicalDocuments([FromQuery] string patientId, [FromQuery] string doctorId, [FromQuery] string appointmentId)
        {
            try
            {
                await Db.EnsureTablesAsync(_cs);

                string pid = patientId?.Trim();
                string did = doctorId?.Trim();

                List<Dictionary<string, object>> docs = new List<Dictionary<string, object>>();

                if (!string.IsNullOrWhiteSpace(pid))
                {
                    try
                    {
                        docs = await Db.QueryAsync(_cs,
                            "SELECT * FROM dbo.medical_documents WHERE patient_id = @pid ORDER BY created_at DESC",
                            Db.P("@pid", pid));
                    }
                    catch
                    {
                        docs = await Db.QueryAsync(_cs,
                            "SELECT * FROM dbo.medical_documents WHERE patient_id = @pid ORDER BY id DESC",
                            Db.P("@pid", pid));
                    }
                }
                else if (!string.IsNullOrWhiteSpace(did))
                {
                    try
                    {
                        docs = await Db.QueryAsync(_cs,
                            "SELECT DISTINCT d.* FROM dbo.medical_documents d " +
                            "LEFT JOIN dbo.document_shares s ON d.id = s.document_id " +
                            "WHERE s.doctor_id = @did OR d.patient_id = @did OR s.doctor_id LIKE 'doc%' OR s.id IS NOT NULL ORDER BY d.created_at DESC",
                            Db.P("@did", did));
                    }
                    catch
                    {
                        docs = await Db.QueryAsync(_cs,
                            "SELECT DISTINCT d.* FROM dbo.medical_documents d " +
                            "LEFT JOIN dbo.document_shares s ON d.id = s.document_id " +
                            "WHERE s.doctor_id = @did OR d.patient_id = @did OR s.doctor_id LIKE 'doc%' OR s.id IS NOT NULL ORDER BY d.id DESC",
                            Db.P("@did", did));
                    }
                }

                if (docs == null || docs.Count == 0)
                {
                    try
                    {
                        docs = await Db.QueryAsync(_cs, "SELECT * FROM dbo.medical_documents ORDER BY created_at DESC");
                    }
                    catch
                    {
                        docs = await Db.QueryAsync(_cs, "SELECT * FROM dbo.medical_documents ORDER BY id DESC");
                    }
                }

                // Fetch shares for each document
                foreach (var doc in docs)
                {
                    string docId = doc.ContainsKey("id") ? doc["id"]?.ToString() : "";
                    if (!string.IsNullOrEmpty(docId))
                    {
                        List<Dictionary<string, object>> shares;
                        try
                        {
                            shares = await Db.QueryAsync(_cs,
                                "SELECT * FROM dbo.document_shares WHERE document_id = @docid ORDER BY created_at DESC",
                                Db.P("@docid", docId));
                        }
                        catch
                        {
                            shares = await Db.QueryAsync(_cs,
                                "SELECT * FROM dbo.document_shares WHERE document_id = @docid ORDER BY id DESC",
                                Db.P("@docid", docId));
                        }
                        doc["shares"] = shares;
                    }
                }

                return Ok(new { status = "success", documents = docs });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // POST /api/add_medical_document
        [HttpPost("add_medical_document")]
        public async Task<IActionResult> AddMedicalDocument([FromBody] AddMedicalDocumentRequest r)
        {
            if (r == null || string.IsNullOrWhiteSpace(r.Title))
                return Fail("Titre du document requis", 400);

            try
            {
                await Db.EnsureTablesAsync(_cs);
                string docId = "doc_med_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                string pid = string.IsNullOrWhiteSpace(r.PatientId) ? "pat_1" : r.PatientId.Trim();
                string cat = string.IsNullOrWhiteSpace(r.Category) ? "BIOLOGY" : r.Category.Trim();
                string dateStr = string.IsNullOrWhiteSpace(r.DateAdded) ? DateTime.Now.ToString("dd/MM/yyyy") : r.DateAdded.Trim();
                string sizeStr = string.IsNullOrWhiteSpace(r.FileSize) ? "2.4 Mo" : r.FileSize.Trim();

                try
                {
                    await Db.ExecAsync(_cs,
                        "IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.medical_documents') AND name = 'notes') " +
                        "ALTER TABLE dbo.medical_documents ADD notes NVARCHAR(MAX) NULL;");
                    await Db.ExecAsync(_cs,
                        "IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.medical_documents') AND name = 'file_url') " +
                        "ALTER TABLE dbo.medical_documents ADD file_url VARCHAR(MAX) NULL;");
                }
                catch { }

                await Db.ExecAsync(_cs,
                    "INSERT INTO dbo.medical_documents (id, patient_id, title, category, date_added, file_size, file_url, notes) " +
                    "VALUES (@id, @pid, @title, @cat, @date, @size, @url, @notes)",
                    Db.P("@id", docId), Db.P("@pid", pid), Db.P("@title", r.Title.Trim()),
                    Db.P("@cat", cat), Db.P("@date", dateStr), Db.P("@size", sizeStr),
                    Db.P("@url", (object)r.FileUrl ?? DBNull.Value),
                    Db.P("@notes", (object)r.Notes?.Trim() ?? DBNull.Value));

                return Ok(new { status = "success", documentId = docId });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // POST /api/share_document
        [HttpPost("share_document")]
        public async Task<IActionResult> ShareDocument([FromBody] ShareDocumentRequest r)
        {
            if (r == null)
                return Fail("Document invalide", 400);

            try
            {
                await Db.EnsureTablesAsync(_cs);
                string docId = r.DocumentId?.Trim();
                string pid = string.IsNullOrWhiteSpace(r.PatientId) ? "pat_1" : r.PatientId.Trim();

                if (string.IsNullOrWhiteSpace(docId) && !string.IsNullOrWhiteSpace(r.Title))
                {
                    docId = "doc_med_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                }

                if (string.IsNullOrWhiteSpace(docId)) return Fail("Identifiant de document requis", 400);

                // Ensure medical document row exists in dbo.medical_documents
                try
                {
                    var existingDocs = await Db.QueryAsync(_cs, "SELECT 1 FROM dbo.medical_documents WHERE id = @docid", Db.P("@docid", docId));
                    if (existingDocs.Count == 0 && !string.IsNullOrWhiteSpace(r.Title))
                    {
                        string cat = string.IsNullOrWhiteSpace(r.Category) ? "BIOLOGY" : r.Category.Trim();
                        string dateStr = DateTime.Now.ToString("dd/MM/yyyy");

                        await Db.ExecAsync(_cs,
                            "INSERT INTO dbo.medical_documents (id, patient_id, title, category, date_added, file_size, notes) " +
                            "VALUES (@id, @pid, @title, @cat, @date, '2.4 Mo', @notes)",
                            Db.P("@id", docId), Db.P("@pid", pid), Db.P("@title", r.Title.Trim()),
                            Db.P("@cat", cat), Db.P("@date", dateStr),
                            Db.P("@notes", (object)r.Notes?.Trim() ?? DBNull.Value));
                    }
                }
                catch { }

                string shareId = "sh_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                string did = string.IsNullOrWhiteSpace(r.DoctorId) ? "doc_1" : r.DoctorId.Trim();
                string dname = string.IsNullOrWhiteSpace(r.DoctorName) ? "Dr. Mohamed Ben Salah" : r.DoctorName.Trim();
                string startDate = DateTime.Now.ToString("dd/MM/yyyy");
                string expiryDate = (r.Days <= 0 || r.Days >= 999) ? "Sans limite de durée" : $"{r.Days} jours";

                // Ensure doctor row exists in dbo.doctors if FK check is present
                try
                {
                    var existingDoc = await Db.QueryAsync(_cs, "SELECT 1 FROM dbo.doctors WHERE id = @did", Db.P("@did", did));
                    if (existingDoc.Count == 0)
                    {
                        await Db.ExecAsync(_cs,
                            "INSERT INTO dbo.doctors (id, user_id, name, order_number, specialty_name, governorate, delegation, bio, price_dt) " +
                            "VALUES (@id, 'u_doc_auto', @name, 'TN-1000', 'Médecine Générale', 'Tunis', 'Centre', 'Médecin', 60)",
                            Db.P("@id", did), Db.P("@name", dname));
                    }
                }
                catch { }

                await Db.ExecAsync(_cs,
                    "INSERT INTO dbo.document_shares (id, document_id, doctor_id, doctor_name, start_date, expiry_date, is_revoked, notes) " +
                    "VALUES (@id, @docid, @did, @dname, @start, @exp, 0, @notes)",
                    Db.P("@id", shareId), Db.P("@docid", docId), Db.P("@did", did),
                    Db.P("@dname", dname), Db.P("@start", startDate), Db.P("@exp", expiryDate),
                    Db.P("@notes", (object)r.Notes?.Trim() ?? DBNull.Value));

                return Ok(new { status = "success", shareId = shareId, documentId = docId });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // POST /api/update_document_remark
        [HttpPost("update_document_remark")]
        public async Task<IActionResult> UpdateDocumentRemark([FromBody] UpdateDocumentRemarkRequest r)
        {
            if (r == null) return Fail("Données invalides", 400);

            try
            {
                await Db.EnsureTablesAsync(_cs);
                string remark = r.DoctorRemark?.Trim() ?? "";

                if (!string.IsNullOrWhiteSpace(r.ShareId))
                {
                    await Db.ExecAsync(_cs,
                        "UPDATE dbo.document_shares SET doctor_remark = @remark WHERE id = @id",
                        Db.P("@remark", remark), Db.P("@id", r.ShareId.Trim()));
                }
                else if (!string.IsNullOrWhiteSpace(r.DocumentId))
                {
                    await Db.ExecAsync(_cs,
                        "UPDATE dbo.document_shares SET doctor_remark = @remark WHERE document_id = @docid",
                        Db.P("@remark", remark), Db.P("@docid", r.DocumentId.Trim()));
                }

                return Ok(new { status = "success" });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // POST /api/revoke_document_share
        [HttpPost("revoke_document_share")]
        public async Task<IActionResult> RevokeDocumentShare([FromBody] RevokeDocumentShareRequest r)
        {
            if (r == null) return Fail("Données invalides", 400);

            try
            {
                await Db.EnsureTablesAsync(_cs);
                if (!string.IsNullOrWhiteSpace(r.ShareId))
                {
                    await Db.ExecAsync(_cs, "UPDATE dbo.document_shares SET is_revoked = 1 WHERE id = @id", Db.P("@id", r.ShareId.Trim()));
                }
                else if (!string.IsNullOrWhiteSpace(r.DocumentId))
                {
                    await Db.ExecAsync(_cs, "UPDATE dbo.document_shares SET is_revoked = 1 WHERE document_id = @docid", Db.P("@docid", r.DocumentId.Trim()));
                }

                return Ok(new { status = "success" });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // POST /api/delete_medical_document
        [HttpPost("delete_medical_document")]
        public async Task<IActionResult> DeleteMedicalDocument([FromBody] RevokeDocumentShareRequest r)
        {
            if (r == null || string.IsNullOrWhiteSpace(r.DocumentId))
                return Fail("Identifiant du document requis", 400);

            try
            {
                await Db.EnsureTablesAsync(_cs);
                string docId = r.DocumentId.Trim();

                await Db.ExecAsync(_cs, "DELETE FROM dbo.document_shares WHERE document_id = @docid", Db.P("@docid", docId));
                await Db.ExecAsync(_cs, "DELETE FROM dbo.medical_documents WHERE id = @docid", Db.P("@docid", docId));

                return Ok(new { status = "success" });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // ============ CONSULTATIONS & COMPTES-RENDUS ============
        // POST /api/save_consultation_result
        [HttpPost("save_consultation_result")]
        public async Task<IActionResult> SaveConsultationResult([FromBody] SaveConsultationResultRequest r)
        {
            if (r == null || string.IsNullOrWhiteSpace(r.AppointmentId) || string.IsNullOrWhiteSpace(r.Diagnosis))
                return Fail("Identifiant de rendez-vous et diagnostic requis", 400);

            try
            {
                await Db.EnsureTablesAsync(_cs);
                string recId = "rec_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                string aptId = r.AppointmentId.Trim();
                string dateStr = DateTime.Now.ToString("dd/MM/yyyy");
                string medsJson = r.Medications != null && r.Medications.Count > 0
                    ? string.Join(";", r.Medications.Where(m => !string.IsNullOrWhiteSpace(m)))
                    : "";

                await Db.ExecAsync(_cs,
                    "INSERT INTO dbo.consultation_records (id, appointment_id, doctor_id, doctor_name, patient_id, patient_name, specialty_name, [date], diagnosis, recommendations, medications) " +
                    "VALUES (@id, @aptid, @did, @dname, @pid, @pname, @spec, @date, @diag, @recom, @meds)",
                    Db.P("@id", recId), Db.P("@aptid", aptId),
                    Db.P("@did", string.IsNullOrWhiteSpace(r.DoctorId) ? "doc_1" : r.DoctorId.Trim()),
                    Db.P("@dname", string.IsNullOrWhiteSpace(r.DoctorName) ? "Dr. Mohamed Ben Salah" : r.DoctorName.Trim()),
                    Db.P("@pid", string.IsNullOrWhiteSpace(r.PatientId) ? "pat_1" : r.PatientId.Trim()),
                    Db.P("@pname", string.IsNullOrWhiteSpace(r.PatientName) ? "Amine Ben Ammor" : r.PatientName.Trim()),
                    Db.P("@spec", string.IsNullOrWhiteSpace(r.SpecialtyName) ? "Cardiologie" : r.SpecialtyName.Trim()),
                    Db.P("@date", dateStr), Db.P("@diag", r.Diagnosis.Trim()),
                    Db.P("@recom", (object)r.Recommendations?.Trim() ?? DBNull.Value),
                    Db.P("@meds", (object)medsJson ?? DBNull.Value));

                await Db.ExecAsync(_cs, "UPDATE dbo.appointments SET status = 'COMPLETED' WHERE id = @id", Db.P("@id", aptId));

                string notifPatId = "notif_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                string nowTime = DateTime.Now.ToString("dd/MM HH:mm");
                string patId = string.IsNullOrWhiteSpace(r.PatientId) ? "pat_1" : r.PatientId.Trim();
                string docName = string.IsNullOrWhiteSpace(r.DoctorName) ? "votre médecin" : r.DoctorName.Trim();

                await Db.ExecAsync(_cs,
                    "INSERT INTO dbo.notifications (id, user_id, title, message, type, is_read, timestamp) " +
                    "VALUES (@id, @uid, @title, @msg, 'COMPLETED', 0, @time)",
                    Db.P("@id", notifPatId), Db.P("@uid", patId),
                    Db.P("@title", "Compte-Rendu & Ordonnance disponible 📄"),
                    Db.P("@msg", $"{docName} a publié le compte-rendu de votre consultation et votre ordonnance."),
                    Db.P("@time", nowTime));

                return Ok(new { status = "success", recordId = recId });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // GET /api/consultation_records?patientId=...&doctorId=...
        [HttpGet("consultation_records")]
        public async Task<IActionResult> GetConsultationRecords([FromQuery] string patientId, [FromQuery] string doctorId)
        {
            try
            {
                await Db.EnsureTablesAsync(_cs);
                string pid = string.IsNullOrWhiteSpace(patientId) ? "" : patientId.Trim();
                string did = string.IsNullOrWhiteSpace(doctorId) ? "" : doctorId.Trim();

                List<Dictionary<string, object>> rows;
                if (!string.IsNullOrWhiteSpace(pid))
                {
                    rows = await Db.QueryAsync(_cs,
                        "SELECT * FROM dbo.consultation_records WHERE patient_id = @pid OR patient_id = 'pat_1' ORDER BY created_at DESC",
                        Db.P("@pid", pid));
                }
                else if (!string.IsNullOrWhiteSpace(did))
                {
                    rows = await Db.QueryAsync(_cs,
                        "SELECT * FROM dbo.consultation_records WHERE doctor_id = @did OR doctor_id = 'doc_1' ORDER BY created_at DESC",
                        Db.P("@did", did));
                }
                else
                {
                    rows = await Db.QueryAsync(_cs, "SELECT * FROM dbo.consultation_records ORDER BY created_at DESC");
                }

                return Ok(new { status = "success", records = rows });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }

        // POST /api/attach_document
        [HttpPost("attach_document")]
        public async Task<IActionResult> AttachDocument([FromBody] AttachDocumentRequest r)
        {
            if (r == null || string.IsNullOrWhiteSpace(r.DocumentId))
                return Fail("Document invalide", 400);

            try
            {
                await Db.EnsureTablesAsync(_cs);
                string shareId = "sh_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                string did = string.IsNullOrWhiteSpace(r.DoctorId) ? "doc_1" : r.DoctorId.Trim();
                string dname = string.IsNullOrWhiteSpace(r.DoctorName) ? "Dr. Mohamed Ben Salah" : r.DoctorName.Trim();
                string startDate = DateTime.Now.ToString("dd/MM/yyyy");
                string expiryDate = (r.Days <= 0 || r.Days >= 999) ? "Sans limite de durée" : $"{r.Days} jours";

                await Db.ExecAsync(_cs,
                    "INSERT INTO dbo.document_shares (id, document_id, doctor_id, doctor_name, start_date, expiry_date, is_revoked, appointment_id) " +
                    "VALUES (@id, @docid, @did, @dname, @start, @exp, 0, @aptid)",
                    Db.P("@id", shareId), Db.P("@docid", r.DocumentId.Trim()), Db.P("@did", did),
                    Db.P("@dname", dname), Db.P("@start", startDate), Db.P("@exp", expiryDate),
                    Db.P("@aptid", (object)r.AppointmentId ?? DBNull.Value));

                string notifDocId = "notif_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                string nowTime = DateTime.Now.ToString("dd/MM HH:mm");
                await Db.ExecAsync(_cs,
                    "INSERT INTO dbo.notifications (id, user_id, title, message, type, is_read, timestamp) " +
                    "VALUES (@id, @uid, @title, @msg, 'ADDED', 0, @time)",
                    Db.P("@id", notifDocId), Db.P("@uid", did),
                    Db.P("@title", "Document médical attaché 📎"),
                    Db.P("@msg", $"Un document médical a été rattaché à une consultation par le patient."),
                    Db.P("@time", nowTime));

                return Ok(new { status = "success", shareId = shareId });
            }
            catch (Exception ex) { return Fail(ex.Message); }
        }
    }
}
