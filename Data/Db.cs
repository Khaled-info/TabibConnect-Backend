using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace TabibConnect.Api.Data
{
    /// <summary>Petit utilitaire ADO.NET (sans Entity Framework ni modèles à maintenir).</summary>
    public static class Db
    {
        private static bool _tablesChecked = false;
        private static readonly SemaphoreSlim _initLock = new SemaphoreSlim(1, 1);

        public static async Task EnsureDatabaseExistsAsync(string cs)
        {
            var builder = new SqlConnectionStringBuilder(cs);
            string targetDb = builder.InitialCatalog;
            if (string.IsNullOrWhiteSpace(targetDb) ||
                targetDb.Equals("master", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            builder.InitialCatalog = "master";
            using var masterConn = new SqlConnection(builder.ConnectionString);
            await masterConn.OpenAsync();
            using var createCmd = new SqlCommand(
                "IF DB_ID(@dbName) IS NULL BEGIN DECLARE @sql NVARCHAR(MAX) = N'CREATE DATABASE ' + QUOTENAME(@dbName); EXEC(@sql); END;",
                masterConn);
            createCmd.Parameters.Add(P("@dbName", targetDb));
            await createCmd.ExecuteNonQueryAsync();
        }

        public static async Task EnsureTablesAsync(string cs)
        {
            if (_tablesChecked) return;
            await _initLock.WaitAsync();
            try
            {
                if (_tablesChecked) return;
                await EnsureDatabaseExistsAsync(cs);

                using var conn = new SqlConnection(cs);
                await conn.OpenAsync();
                string sql = @"
IF OBJECT_ID(N'dbo.users', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.users (
        id VARCHAR(64) NOT NULL PRIMARY KEY,
        phone VARCHAR(20) NOT NULL UNIQUE,
        password_hash VARCHAR(255) NOT NULL,
        full_name NVARCHAR(100) NOT NULL,
        email VARCHAR(100) NULL,
        role VARCHAR(20) NOT NULL DEFAULT 'PATIENT',
        language VARCHAR(5) NOT NULL DEFAULT 'FR',
        created_at DATETIME NOT NULL DEFAULT GETDATE()
    );
END;

IF OBJECT_ID(N'dbo.patients', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.patients (
        id VARCHAR(64) NOT NULL PRIMARY KEY,
        user_id VARCHAR(64) NOT NULL,
        birth_date VARCHAR(20) NULL,
        gender NVARCHAR(10) NULL,
        governorate NVARCHAR(50) NOT NULL,
        delegation NVARCHAR(50) NULL DEFAULT 'Centre',
        blood_type VARCHAR(5) DEFAULT 'O+',
        allergies NVARCHAR(MAX) NULL,
        antecedents NVARCHAR(MAX) NULL,
        CONSTRAINT FK_patients_users FOREIGN KEY (user_id) REFERENCES dbo.users(id) ON DELETE CASCADE
    );
END
ELSE
BEGIN
    IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.patients') AND name = 'delegation')
    BEGIN
        ALTER TABLE dbo.patients ADD delegation NVARCHAR(50) NULL DEFAULT 'Centre';
    END
END;

IF OBJECT_ID(N'dbo.doctors', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.doctors (
        id VARCHAR(64) NOT NULL PRIMARY KEY,
        user_id VARCHAR(64) NOT NULL,
        name NVARCHAR(100) NOT NULL,
        order_number VARCHAR(50) NOT NULL,
        specialty_name NVARCHAR(100) NOT NULL,
        governorate NVARCHAR(50) NOT NULL,
        delegation NVARCHAR(50) NOT NULL DEFAULT 'Centre',
        bio NVARCHAR(MAX) NULL,
        languages NVARCHAR(255) DEFAULT 'Français, Arabe',
        price_dt INT NOT NULL DEFAULT 60,
        validation_status VARCHAR(20) DEFAULT 'APPROVED',
        rating FLOAT DEFAULT 5.0,
        review_count INT DEFAULT 0,
        is_favorite BIT DEFAULT 0,
        photo_url VARCHAR(255) NULL,
        available_slots NVARCHAR(MAX) NULL,
        CONSTRAINT FK_doctors_users FOREIGN KEY (user_id) REFERENCES dbo.users(id) ON DELETE CASCADE
    );
END;

IF OBJECT_ID(N'dbo.appointments', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.appointments (
        id VARCHAR(64) NOT NULL PRIMARY KEY,
        patient_id VARCHAR(64) NOT NULL,
        patient_name NVARCHAR(100) NOT NULL,
        doctor_id VARCHAR(64) NOT NULL,
        doctor_name NVARCHAR(100) NOT NULL,
        specialty_name NVARCHAR(100) NOT NULL,
        date NVARCHAR(20) NOT NULL,
        time_slot VARCHAR(10) NOT NULL,
        motif NVARCHAR(MAX) NOT NULL,
        beneficiary NVARCHAR(100) DEFAULT 'Moi-même',
        price_dt INT NOT NULL,
        status VARCHAR(20) DEFAULT 'PENDING',
        is_paid BIT DEFAULT 1,
        payment_method NVARCHAR(100) DEFAULT 'Carte Bancaire (e-Dinar)',
        consultation_type VARCHAR(50) DEFAULT 'IN_PERSON',
        created_at DATETIME NOT NULL DEFAULT GETDATE()
    );
END
ELSE
BEGIN
    IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.appointments') AND name = 'created_at')
    BEGIN
        ALTER TABLE dbo.appointments ADD created_at DATETIME NULL;
    END;
    IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.appointments') AND name = 'consultation_type')
    BEGIN
        ALTER TABLE dbo.appointments ADD consultation_type VARCHAR(50) NULL DEFAULT 'IN_PERSON';
    END;
END;

IF OBJECT_ID(N'dbo.relatives', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.relatives (
        id VARCHAR(64) NOT NULL PRIMARY KEY,
        patient_id VARCHAR(64) NOT NULL,
        name NVARCHAR(100) NOT NULL,
        relation NVARCHAR(50) NOT NULL,
        created_at DATETIME NOT NULL DEFAULT GETDATE()
    );
END
ELSE
BEGIN
    IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.relatives') AND name = 'created_at')
    BEGIN
        ALTER TABLE dbo.relatives ADD created_at DATETIME NULL;
    END
END;

IF OBJECT_ID(N'dbo.health_metrics', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.health_metrics (
        id VARCHAR(64) NOT NULL PRIMARY KEY,
        patient_id VARCHAR(64) NOT NULL,
        metric_type VARCHAR(50) NOT NULL DEFAULT 'HEART_RATE',
        metric_value FLOAT NOT NULL,
        secondary_value FLOAT NULL,
        recorded_date NVARCHAR(50) NOT NULL,
        notes NVARCHAR(MAX) NULL,
        disease_name NVARCHAR(100) NULL,
        created_at DATETIME NOT NULL DEFAULT GETDATE()
    );
END
ELSE
BEGIN
    IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.health_metrics') AND name = 'secondary_value')
    BEGIN
        ALTER TABLE dbo.health_metrics ADD secondary_value FLOAT NULL;
    END;
    IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.health_metrics') AND name = 'notes')
    BEGIN
        ALTER TABLE dbo.health_metrics ADD notes NVARCHAR(MAX) NULL;
    END;
    IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.health_metrics') AND name = 'disease_name')
    BEGIN
        ALTER TABLE dbo.health_metrics ADD disease_name NVARCHAR(100) NULL;
    END;
END;

IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.doctors') AND name = 'subscription_expiry_date')
BEGIN
    ALTER TABLE dbo.doctors ADD subscription_expiry_date NVARCHAR(50) NULL DEFAULT '02/11/2027';
END;

IF OBJECT_ID(N'dbo.doctor_schedules', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.doctor_schedules (
        id VARCHAR(64) NOT NULL PRIMARY KEY,
        doctor_id VARCHAR(64) NOT NULL,
        day_name_fr NVARCHAR(20) NOT NULL,
        is_open BIT NOT NULL DEFAULT 1,
        start_time VARCHAR(10) NOT NULL DEFAULT '08:30',
        end_time VARCHAR(10) NOT NULL DEFAULT '17:30',
        slot_duration_minutes INT NOT NULL DEFAULT 30,
        created_at DATETIME NOT NULL DEFAULT GETDATE()
    );
END;

IF OBJECT_ID(N'dbo.doctor_vacations', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.doctor_vacations (
        id VARCHAR(64) NOT NULL PRIMARY KEY,
        doctor_id VARCHAR(64) NOT NULL,
        vacation_date NVARCHAR(20) NOT NULL,
        reason NVARCHAR(100) NULL DEFAULT 'Congé exceptionnel',
        created_at DATETIME NOT NULL DEFAULT GETDATE()
    );
END;

IF OBJECT_ID(N'dbo.doctor_revenues', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.doctor_revenues (
        id VARCHAR(64) NOT NULL PRIMARY KEY,
        doctor_id VARCHAR(64) NOT NULL,
        appointment_id VARCHAR(64) NULL,
        patient_name NVARCHAR(100) NOT NULL,
        amount_dt INT NOT NULL,
        day_name NVARCHAR(20) NOT NULL,
        consultation_type VARCHAR(50) DEFAULT 'IN_PERSON',
        transaction_date DATETIME NOT NULL DEFAULT GETDATE(),
        payment_method NVARCHAR(100) DEFAULT 'e-Dinar'
    );
END;

IF OBJECT_ID(N'dbo.notifications', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.notifications (
        id VARCHAR(64) NOT NULL PRIMARY KEY,
        user_id VARCHAR(64) NOT NULL,
        title NVARCHAR(200) NOT NULL,
        message NVARCHAR(MAX) NOT NULL,
        type VARCHAR(50) NOT NULL DEFAULT 'CONFIRMED',
        is_read BIT NOT NULL DEFAULT 0,
        timestamp NVARCHAR(50) NOT NULL,
        created_at DATETIME NOT NULL DEFAULT GETDATE()
    );
END;

IF OBJECT_ID(N'dbo.chat_messages', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.chat_messages (
        id VARCHAR(64) NOT NULL PRIMARY KEY,
        sender_id VARCHAR(64) NOT NULL,
        sender_name NVARCHAR(100) NOT NULL,
        receiver_id VARCHAR(64) NOT NULL,
        receiver_name NVARCHAR(100) NOT NULL,
        text NVARCHAR(MAX) NOT NULL,
        is_doctor BIT NOT NULL DEFAULT 0,
        timestamp NVARCHAR(50) NOT NULL,
        is_read BIT NOT NULL DEFAULT 0,
        created_at DATETIME NOT NULL DEFAULT GETDATE()
    );
END
ELSE
BEGIN
    IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.chat_messages') AND name = 'sender_id')
    BEGIN
        ALTER TABLE dbo.chat_messages ADD sender_id VARCHAR(64) NULL;
    END;
    IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.chat_messages') AND name = 'receiver_id')
    BEGIN
        ALTER TABLE dbo.chat_messages ADD receiver_id VARCHAR(64) NULL;
    END;
    IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.chat_messages') AND name = 'receiver_name')
    BEGIN
        ALTER TABLE dbo.chat_messages ADD receiver_name NVARCHAR(100) NULL;
    END;
    IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.chat_messages') AND name = 'is_read')
    BEGIN
        ALTER TABLE dbo.chat_messages ADD is_read BIT NOT NULL DEFAULT 0;
    END;
    IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.chat_messages') AND name = 'created_at')
    BEGIN
        ALTER TABLE dbo.chat_messages ADD created_at DATETIME NULL DEFAULT GETDATE();
    END;
END;

IF OBJECT_ID(N'dbo.medical_documents', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.medical_documents (
        id VARCHAR(64) NOT NULL PRIMARY KEY,
        patient_id VARCHAR(64) NOT NULL,
        title NVARCHAR(255) NOT NULL,
        category VARCHAR(50) NOT NULL,
        date_added VARCHAR(50) NOT NULL,
        file_size VARCHAR(50) NULL,
        file_url VARCHAR(MAX) NULL,
        notes NVARCHAR(MAX) NULL,
        created_at DATETIME NOT NULL DEFAULT GETDATE()
    );
END
ELSE
BEGIN
    IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.medical_documents') AND name = 'notes')
    BEGIN
        ALTER TABLE dbo.medical_documents ADD notes NVARCHAR(MAX) NULL;
    END;
    IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.medical_documents') AND name = 'file_url')
    BEGIN
        ALTER TABLE dbo.medical_documents ADD file_url VARCHAR(MAX) NULL;
    END;
    IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.medical_documents') AND name = 'created_at')
    BEGIN
        ALTER TABLE dbo.medical_documents ADD created_at DATETIME NULL DEFAULT GETDATE();
    END;
    BEGIN TRY
        ALTER TABLE dbo.medical_documents ALTER COLUMN file_url VARCHAR(MAX) NULL;
    END TRY
    BEGIN CATCH
    END CATCH;
END;

IF OBJECT_ID(N'dbo.document_shares', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.document_shares (
        id VARCHAR(64) NOT NULL PRIMARY KEY,
        document_id VARCHAR(64) NOT NULL,
        doctor_id VARCHAR(64) NOT NULL,
        doctor_name NVARCHAR(100) NOT NULL,
        start_date VARCHAR(50) NOT NULL,
        expiry_date VARCHAR(50) NOT NULL,
        is_revoked BIT DEFAULT 0,
        appointment_id VARCHAR(64) NULL,
        notes NVARCHAR(MAX) NULL,
        doctor_remark NVARCHAR(MAX) NULL,
        created_at DATETIME NOT NULL DEFAULT GETDATE()
    );
END
ELSE
BEGIN
    IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.document_shares') AND name = 'appointment_id')
    BEGIN
        ALTER TABLE dbo.document_shares ADD appointment_id VARCHAR(64) NULL;
    END;
    IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.document_shares') AND name = 'notes')
    BEGIN
        ALTER TABLE dbo.document_shares ADD notes NVARCHAR(MAX) NULL;
    END;
    IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.document_shares') AND name = 'doctor_remark')
    BEGIN
        ALTER TABLE dbo.document_shares ADD doctor_remark NVARCHAR(MAX) NULL;
    END;
    IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('dbo.document_shares') AND name = 'created_at')
    BEGIN
        ALTER TABLE dbo.document_shares ADD created_at DATETIME NULL DEFAULT GETDATE();
    END;
END;

IF OBJECT_ID(N'dbo.consultation_records', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.consultation_records (
        id VARCHAR(64) NOT NULL PRIMARY KEY,
        appointment_id VARCHAR(64) NOT NULL,
        doctor_id VARCHAR(64) NULL,
        doctor_name NVARCHAR(100) NOT NULL,
        patient_id VARCHAR(64) NULL,
        patient_name NVARCHAR(100) NOT NULL,
        specialty_name NVARCHAR(100) NOT NULL,
        date NVARCHAR(50) NOT NULL,
        diagnosis NVARCHAR(MAX) NOT NULL,
        recommendations NVARCHAR(MAX) NULL,
        medications NVARCHAR(MAX) NULL,
        created_at DATETIME NOT NULL DEFAULT GETDATE()
    );
END;";
                using var cmd = new SqlCommand(sql, conn);
                await cmd.ExecuteNonQueryAsync();
                _tablesChecked = true;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[Db.EnsureTablesAsync] Database initialization failed: {ex.Message}");
                throw;
            }
            finally
            {
                _initLock.Release();
            }
        }

        public static async Task SeedDemoDataAsync(string cs)
        {
            var rows = await QueryAsync(cs, "SELECT COUNT(*) AS nb FROM dbo.users");
            int count = rows.Count > 0 && rows[0].ContainsKey("nb") ? Convert.ToInt32(rows[0]["nb"]) : 0;
            if (count > 0) return;

            string seedSql = @"
IF NOT EXISTS (SELECT 1 FROM dbo.users WHERE id = 'u_pat_1')
BEGIN
    INSERT INTO dbo.users (id, phone, password_hash, full_name, email, role, language)
    VALUES ('u_pat_1', '+216 98 123 456', '123456', N'Amine Ben Ammor', 'amine.ben.ammor@tabibconnect.tn', 'PATIENT', 'FR');
END;

IF NOT EXISTS (SELECT 1 FROM dbo.patients WHERE id = 'pat_1')
BEGIN
    INSERT INTO dbo.patients (id, user_id, birth_date, gender, governorate, delegation, blood_type, allergies, antecedents)
    VALUES ('pat_1', 'u_pat_1', '14/05/1990', N'Homme', N'Kasserine', N'Centre Ville', 'O+', N'Pénicilline', N'Hypertension artérielle légère');
END;

IF NOT EXISTS (SELECT 1 FROM dbo.users WHERE id = 'u_doc_1')
BEGIN
    INSERT INTO dbo.users (id, phone, password_hash, full_name, email, role, language)
    VALUES ('u_doc_1', '+216 22 000 111', '123456', N'Dr. Mohamed Ben Salah', 'mohamed.bensalah@tabibconnect.tn', 'DOCTOR', 'FR');
END;

IF NOT EXISTS (SELECT 1 FROM dbo.doctors WHERE id = 'doc_1')
BEGIN
    INSERT INTO dbo.doctors (id, user_id, name, order_number, specialty_name, governorate, delegation, bio, price_dt, rating, review_count, is_favorite)
    VALUES ('doc_1', 'u_doc_1', N'Dr. Mohamed Ben Salah', 'TN-12845', N'Cardiologie', N'Tunis', N'Centre Ville', N'Spécialiste en cardiologie interventionnelle avec plus de 15 ans d''expérience.', 60, 4.9, 42, 1);
END;";
            await ExecAsync(cs, seedSql);
        }

        public static SqlParameter P(string name, object value)
        {
            return new SqlParameter(name, value ?? DBNull.Value);
        }

        /// <summary>Exécute un SELECT et renvoie les lignes. Les valeurs NULL sont omises du JSON.</summary>
        public static async Task<List<Dictionary<string, object>>> QueryAsync(
            string cs, string sql, params SqlParameter[] ps)
        {
            var list = new List<Dictionary<string, object>>();
            using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddRange(ps);
            using var rd = await cmd.ExecuteReaderAsync();
            while (await rd.ReadAsync())
            {
                var row = new Dictionary<string, object>();
                for (int i = 0; i < rd.FieldCount; i++)
                {
                    if (!rd.IsDBNull(i)) row[rd.GetName(i)] = rd.GetValue(i);
                }
                list.Add(row);
            }
            return list;
        }

        /// <summary>INSERT / UPDATE hors transaction.</summary>
        public static async Task<int> ExecAsync(string cs, string sql, params SqlParameter[] ps)
        {
            using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddRange(ps);
            return await cmd.ExecuteNonQueryAsync();
        }

        /// <summary>INSERT / UPDATE dans une transaction existante.</summary>
        public static async Task<int> ExecAsync(
            SqlConnection conn, SqlTransaction tx, string sql, params SqlParameter[] ps)
        {
            using var cmd = new SqlCommand(sql, conn, tx);
            cmd.Parameters.AddRange(ps);
            return await cmd.ExecuteNonQueryAsync();
        }
    }
}
