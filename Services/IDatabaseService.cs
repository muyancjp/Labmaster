using Labmaster.Models;
using MicroscopeTempController.Models;
using System;
using System.Collections.Generic;

namespace MicroscopeTempController.Services
{
    public interface IDatabaseService
    {
        void Initialize();

        void InsertRecord(TemperatureRecord record);
        void InsertRecords(IEnumerable<TemperatureRecord> records);
        List<TemperatureRecord> GetRecords(DateTime startTime, DateTime endTime);
        List<TemperatureRecord> GetRecentRecords(int count);
        int DeleteRecordsBefore(DateTime cutoffDate);
        long GetDatabaseSizeBytes();
        void ExportToCsv(string filePath, DateTime startTime, DateTime endTime);
    }
}
