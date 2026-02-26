using Labmaster.Models;
using Microsoft.Data.Sqlite;
using MicroscopeTempController.Models;
using Serilog;
using System;
using System.Collections.Generic;
using System.IO;

namespace Labmaster.Services
{
    public class ExperimentDatabaseService
    {
        private readonly string _connectionString;
        private readonly string _dbPath;

        public ExperimentDatabaseService(string dbPath)
        {
            _dbPath = dbPath;
            var directory = Path.GetDirectoryName(dbPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }
            _connectionString = $"Data Source={dbPath}";
            InitializeDatabase();
        }

        private void InitializeDatabase()
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            var command = connection.CreateCommand();
            command.CommandText = @"
                CREATE TABLE IF NOT EXISTS experiments (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    name TEXT NOT NULL,
                    operator TEXT DEFAULT '',
                    sample_info TEXT DEFAULT '',
                    sample_id TEXT DEFAULT '',
                    control_mode TEXT DEFAULT '',
                    program_json TEXT DEFAULT '',
                    sv_summary TEXT DEFAULT '',
                    notes TEXT DEFAULT '',
                    tags TEXT DEFAULT '',
                    status TEXT DEFAULT 'created',
                    created_at TEXT NOT NULL,
                    started_at TEXT,
                    ended_at TEXT,
                    duration_seconds INTEGER,
                    pv_min REAL,
                    pv_max REAL,
                    pv_avg REAL,
                    record_count INTEGER DEFAULT 0
                );

                CREATE TABLE IF NOT EXISTS temperature_records (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    experiment_id INTEGER NOT NULL,
                    timestamp TEXT NOT NULL,
                    pv REAL,
                    sv REAL,
                    mv REAL,
                    deviation REAL,
                    mode_info TEXT DEFAULT '',
                    alarm TEXT DEFAULT '',
                    FOREIGN KEY (experiment_id) REFERENCES experiments(id) ON DELETE CASCADE
                );

                CREATE INDEX IF NOT EXISTS idx_records_experiment ON temperature_records(experiment_id);
                CREATE INDEX IF NOT EXISTS idx_records_timestamp ON temperature_records(timestamp);
                CREATE INDEX IF NOT EXISTS idx_experiments_status ON experiments(status);

                CREATE TABLE IF NOT EXISTS operators (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    name TEXT UNIQUE NOT NULL
                );
            ";
            command.ExecuteNonQuery();

            Log.Information("实验数据库初始化完成: {DbPath}", _dbPath);
        }

        public long CreateExperiment(Experiment exp)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            var command = connection.CreateCommand();
            command.CommandText = @"
                INSERT INTO experiments (name, operator, sample_info, sample_id, control_mode, program_json, notes, tags, status, created_at)
                VALUES ($name, $operator, $sample_info, $sample_id, $control_mode, $program_json, $notes, $tags, $status, $created_at);
                SELECT last_insert_rowid();
            ";
            command.Parameters.AddWithValue("$name", exp.Name);
            command.Parameters.AddWithValue("$operator", exp.Operator ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$sample_info", exp.SampleInfo ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$sample_id", exp.SampleId ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$control_mode", exp.ControlMode ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$program_json", exp.ProgramJson ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$notes", exp.Notes ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$tags", exp.Tags ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$status", exp.Status ?? "created");
            command.Parameters.AddWithValue("$created_at", exp.CreatedAt.ToString("o"));

            return (long)command.ExecuteScalar()!;
        }

        public void UpdateExperiment(Experiment exp)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            var command = connection.CreateCommand();
            command.CommandText = @"
                UPDATE experiments SET
                    name = $name,
                    operator = $operator,
                    sample_info = $sample_info,
                    sample_id = $sample_id,
                    control_mode = $control_mode,
                    program_json = $program_json,
                    notes = $notes,
                    tags = $tags,
                    status = $status,
                    started_at = $started_at,
                    ended_at = $ended_at,
                    duration_seconds = $duration_seconds,
                    sv_summary = $sv_summary,
                    pv_min = $pv_min,
                    pv_max = $pv_max,
                    pv_avg = $pv_avg
                WHERE id = $id
            ";
            command.Parameters.AddWithValue("$id", exp.Id);
            command.Parameters.AddWithValue("$name", exp.Name);
            command.Parameters.AddWithValue("$operator", exp.Operator ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$sample_info", exp.SampleInfo ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$sample_id", exp.SampleId ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$control_mode", exp.ControlMode ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$program_json", exp.ProgramJson ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$notes", exp.Notes ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$tags", exp.Tags ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$status", exp.Status ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$started_at", exp.StartedAt?.ToString("o") ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$ended_at", exp.EndedAt?.ToString("o") ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$duration_seconds", exp.DurationSeconds ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$sv_summary", exp.SvSummary ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$pv_min", exp.PvMin ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$pv_max", exp.PvMax ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$pv_avg", exp.PvAvg ?? (object)DBNull.Value);

            command.ExecuteNonQuery();
        }

        public void StartExperiment(long expId)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            var command = connection.CreateCommand();
            command.CommandText = @"
                UPDATE experiments SET status = 'running', started_at = $started_at WHERE id = $id
            ";
            command.Parameters.AddWithValue("$id", expId);
            command.Parameters.AddWithValue("$started_at", DateTime.Now.ToString("o"));
            command.ExecuteNonQuery();
        }

        public void EndExperiment(long expId, string status = "completed")
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            var getCmd = connection.CreateCommand();
            getCmd.CommandText = "SELECT started_at FROM experiments WHERE id = $id";
            getCmd.Parameters.AddWithValue("$id", expId);
            var startedAtStr = getCmd.ExecuteScalar() as string;
            
            int? durationSeconds = null;
            if (!string.IsNullOrEmpty(startedAtStr) && DateTime.TryParse(startedAtStr, out var startedAt))
            {
                durationSeconds = (int)(DateTime.Now - startedAt).TotalSeconds;
            }

            var command = connection.CreateCommand();
            command.CommandText = @"
                UPDATE experiments SET status = $status, ended_at = $ended_at, duration_seconds = $duration WHERE id = $id
            ";
            command.Parameters.AddWithValue("$id", expId);
            command.Parameters.AddWithValue("$status", status);
            command.Parameters.AddWithValue("$ended_at", DateTime.Now.ToString("o"));
            command.Parameters.AddWithValue("$duration", durationSeconds.HasValue ? (object)durationSeconds.Value : DBNull.Value);
            command.ExecuteNonQuery();

            UpdateExperimentStatistics(expId);
        }

        public Experiment? GetExperiment(long id)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            var command = connection.CreateCommand();
            command.CommandText = "SELECT * FROM experiments WHERE id = $id";
            command.Parameters.AddWithValue("$id", id);

            using var reader = command.ExecuteReader();
            if (reader.Read())
            {
                return ReadExperiment(reader);
            }

            return null;
        }

        public List<Experiment> GetExperimentList()
        {
            return GetExperimentList(null, null, null, null, "created_desc");
        }

        public List<Experiment> GetExperimentList(
            string search = null,
            string statusFilter = null,
            DateTime? from = null,
            DateTime? to = null,
            string sortBy = "created_desc")
        {
            var experiments = new List<Experiment>();
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            var sql = "SELECT * FROM experiments WHERE 1=1";
            var cmd = connection.CreateCommand();

            if (!string.IsNullOrEmpty(search))
            {
                sql += " AND (name LIKE $search OR operator LIKE $search OR sample_info LIKE $search OR tags LIKE $search)";
                cmd.Parameters.AddWithValue("$search", $"%{search}%");
            }

            if (!string.IsNullOrEmpty(statusFilter))
            {
                sql += " AND status = $status";
                cmd.Parameters.AddWithValue("$status", statusFilter);
            }

            if (from.HasValue)
            {
                sql += " AND created_at >= $from";
                cmd.Parameters.AddWithValue("$from", from.Value.ToString("o"));
            }

            if (to.HasValue)
            {
                sql += " AND created_at <= $to";
                cmd.Parameters.AddWithValue("$to", to.Value.ToString("o"));
            }

            var orderBy = sortBy switch
            {
                "created_asc" => "created_at ASC",
                "name_asc" => "name ASC",
                "operator" => "operator ASC",
                "duration_desc" => "duration_seconds DESC",
                "duration_asc" => "duration_seconds ASC",
                _ => "created_at DESC"
            };

            sql += $" ORDER BY {orderBy}";
            cmd.CommandText = sql;

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                experiments.Add(ReadExperiment(reader));
            }

            return experiments;
        }

        public void DeleteExperiment(long id)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var transaction = connection.BeginTransaction();

            var deleteRecordsCmd = connection.CreateCommand();
            deleteRecordsCmd.CommandText = "DELETE FROM temperature_records WHERE experiment_id = $id";
            deleteRecordsCmd.Parameters.AddWithValue("$id", id);
            deleteRecordsCmd.ExecuteNonQuery();

            var deleteExpCmd = connection.CreateCommand();
            deleteExpCmd.CommandText = "DELETE FROM experiments WHERE id = $id";
            deleteExpCmd.Parameters.AddWithValue("$id", id);
            deleteExpCmd.ExecuteNonQuery();

            transaction.Commit();
        }

        public void InsertRecord(long experimentId, TemperatureRecord record)
        {
            InsertRecord(experimentId, record.ProcessValue, record.SetValue, 
                record.OutputPercent, record.ProcessValue - record.SetValue, 
                record.Mode ?? "", "");
        }

        public void InsertRecord(long experimentId, double pv, double sv, 
            double mv, double deviation, string modeInfo = "", string alarm = "")
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            var command = connection.CreateCommand();
            command.CommandText = @"
                INSERT INTO temperature_records (experiment_id, timestamp, pv, sv, mv, deviation, mode_info, alarm)
                VALUES ($experiment_id, $timestamp, $pv, $sv, $mv, $deviation, $mode_info, $alarm)
            ";
            command.Parameters.AddWithValue("$experiment_id", experimentId);
            command.Parameters.AddWithValue("$timestamp", DateTime.Now.ToString("o"));
            command.Parameters.AddWithValue("$pv", pv);
            command.Parameters.AddWithValue("$sv", sv);
            command.Parameters.AddWithValue("$mv", mv);
            command.Parameters.AddWithValue("$deviation", deviation);
            command.Parameters.AddWithValue("$mode_info", modeInfo);
            command.Parameters.AddWithValue("$alarm", alarm);
            command.ExecuteNonQuery();
        }

        public List<TemperatureRecord> GetRecords(long experimentId, DateTime? from = null, DateTime? to = null)
        {
            var records = new List<TemperatureRecord>();
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            var sql = "SELECT id, timestamp, pv, sv, mv, deviation, mode_info, alarm FROM temperature_records WHERE experiment_id = $experiment_id";
            var cmd = connection.CreateCommand();
            cmd.Parameters.AddWithValue("$experiment_id", experimentId);

            if (from.HasValue)
            {
                sql += " AND timestamp >= $from";
                cmd.Parameters.AddWithValue("$from", from.Value.ToString("o"));
            }

            if (to.HasValue)
            {
                sql += " AND timestamp <= $to";
                cmd.Parameters.AddWithValue("$to", to.Value.ToString("o"));
            }

            sql += " ORDER BY timestamp";
            cmd.CommandText = sql;

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                records.Add(new TemperatureRecord
                {
                    Id = (int)reader.GetInt64(0),
                    Timestamp = DateTime.Parse(reader.GetString(1)),
                    ProcessValue = reader.GetDouble(2),
                    SetValue = reader.GetDouble(3),
                    OutputPercent = reader.GetDouble(4)
                });
            }

            return records;
        }

        public int GetRecordCount(long experimentId)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM temperature_records WHERE experiment_id = $experiment_id";
            command.Parameters.AddWithValue("$experiment_id", experimentId);
            return Convert.ToInt32(command.ExecuteScalar());
        }

        public void UpdateExperimentStatistics(long expId)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            var command = connection.CreateCommand();
            command.CommandText = @"
                UPDATE experiments SET
                    pv_min = (SELECT MIN(pv) FROM temperature_records WHERE experiment_id = $id),
                    pv_max = (SELECT MAX(pv) FROM temperature_records WHERE experiment_id = $id),
                    pv_avg = (SELECT AVG(pv) FROM temperature_records WHERE experiment_id = $id),
                    record_count = (SELECT COUNT(*) FROM temperature_records WHERE experiment_id = $id)
                WHERE id = $id
            ";
            command.Parameters.AddWithValue("$id", expId);
            command.ExecuteNonQuery();
        }

        public void ExportToCsv(long experimentId, string filePath)
        {
            var records = GetRecords(experimentId);
            using var writer = new StreamWriter(filePath);
            writer.WriteLine("时间,PV(°C),SV(°C),MV(%),偏差(°C),模式,报警");

            foreach (var record in records)
            {
                double deviation = record.ProcessValue - record.SetValue;
                writer.WriteLine($"{record.Timestamp:yyyy-MM-dd HH:mm:ss.fff},{record.ProcessValue},{record.SetValue},{record.OutputPercent},{deviation},{record.Mode},");
            }
        }

        private Experiment ReadExperiment(SqliteDataReader reader)
        {
            return new Experiment
            {
                Id = reader.GetInt64(reader.GetOrdinal("id")),
                Name = reader.GetString(reader.GetOrdinal("name")),
                Operator = GetStringOrDefault(reader, "operator"),
                SampleInfo = GetStringOrDefault(reader, "sample_info"),
                SampleId = GetStringOrDefault(reader, "sample_id"),
                ControlMode = GetStringOrDefault(reader, "control_mode"),
                ProgramJson = GetStringOrDefault(reader, "program_json"),
                Notes = GetStringOrDefault(reader, "notes"),
                Tags = GetStringOrDefault(reader, "tags"),
                Status = GetStringOrDefault(reader, "status") ?? "created",
                CreatedAt = DateTime.Parse(reader.GetString(reader.GetOrdinal("created_at"))),
                StartedAt = GetDateTimeOrNull(reader, "started_at"),
                EndedAt = GetDateTimeOrNull(reader, "ended_at"),
                DurationSeconds = GetIntOrNull(reader, "duration_seconds"),
                SvSummary = GetStringOrDefault(reader, "sv_summary"),
                PvMin = GetDoubleOrNull(reader, "pv_min"),
                PvMax = GetDoubleOrNull(reader, "pv_max"),
                PvAvg = GetDoubleOrNull(reader, "pv_avg"),
                RecordCount = GetIntOrNull(reader, "record_count")
            };
        }

        private string? GetStringOrDefault(SqliteDataReader reader, string columnName)
        {
            var ordinal = reader.GetOrdinal(columnName);
            return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
        }

        private DateTime? GetDateTimeOrNull(SqliteDataReader reader, string columnName)
        {
            var ordinal = reader.GetOrdinal(columnName);
            if (reader.IsDBNull(ordinal)) return null;
            return DateTime.Parse(reader.GetString(ordinal));
        }

        private int? GetIntOrNull(SqliteDataReader reader, string columnName)
        {
            var ordinal = reader.GetOrdinal(columnName);
            if (reader.IsDBNull(ordinal)) return null;
            return reader.GetInt32(ordinal);
        }

        private double? GetDoubleOrNull(SqliteDataReader reader, string columnName)
        {
            var ordinal = reader.GetOrdinal(columnName);
            if (reader.IsDBNull(ordinal)) return null;
            return reader.GetDouble(ordinal);
        }

        public List<string> GetOperators()
        {
            var operators = new List<string>();
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            var command = connection.CreateCommand();
            command.CommandText = "SELECT name FROM operators ORDER BY name";

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                operators.Add(reader.GetString(0));
            }

            return operators;
        }

        public void AddOperator(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;

            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            var command = connection.CreateCommand();
            command.CommandText = "INSERT OR IGNORE INTO operators (name) VALUES ($name)";
            command.Parameters.AddWithValue("$name", name.Trim());
            command.ExecuteNonQuery();
        }

        public void DeleteOperator(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;

            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM operators WHERE name = $name";
            command.Parameters.AddWithValue("$name", name.Trim());
            command.ExecuteNonQuery();
        }
    }
}
