using System.Security.Cryptography;
using System.Text;

var app = new EventRegistrationApp();
app.Run();

public sealed class EventRegistrationApp
{
    private readonly AuditLogger _auditLogger;
    private readonly FileRepository _repository;
    private readonly ReportGenerator _reportGenerator;
    private readonly Validator _validator = new();

    public EventRegistrationApp()
    {
        var storage = new StoragePaths(Directory.GetCurrentDirectory());
        _auditLogger = new AuditLogger(storage);
        _repository = new FileRepository(storage, _auditLogger);
        _reportGenerator = new ReportGenerator(storage, _auditLogger);
    }

    public void Run()
    {
        _repository.InitializeStorage();
        _auditLogger.Log("Start", "Application started.");

        var exit = false;
        while (!exit)
        {
            ShowMenu();
            Console.Write("Choose an option: ");
            var choice = Console.ReadLine()?.Trim();

            try
            {
                switch (choice)
                {
                    case "1":
                        AddRecord();
                        break;
                    case "2":
                        ViewRecords();
                        break;
                    case "3":
                        SearchRecords();
                        break;
                    case "4":
                        UpdateRecord();
                        break;
                    case "5":
                        SoftDeleteRecord();
                        break;
                    case "6":
                        HardDeleteRecord();
                        break;
                    case "7":
                        GenerateReport();
                        break;
                    case "8":
                        exit = true;
                        _auditLogger.Log("Exit", "Application exited.");
                        Console.WriteLine("Goodbye.");
                        break;
                    default:
                        Console.WriteLine("Invalid option. Please choose 1-8.");
                        _auditLogger.Log("Error", $"Invalid menu option: {choice}");
                        break;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.WriteLine("A file error occurred. Please check storage permissions and try again.");
                _auditLogger.Log("Error", ex.Message);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Something went wrong, but the program recovered.");
                _auditLogger.Log("Error", ex.Message);
            }

            if (!exit)
            {
                Console.WriteLine();
                Console.Write("Press Enter to continue...");
                Console.ReadLine();
            }
        }
    }

    private static void ShowMenu()
    {
        SafeClear();
        Console.WriteLine("========================================");
        Console.WriteLine("        EVENT REGISTRATION SYSTEM");
        Console.WriteLine("========================================");
        Console.WriteLine("1. Add record");
        Console.WriteLine("2. View active records");
        Console.WriteLine("3. Search/filter records");
        Console.WriteLine("4. Update record");
        Console.WriteLine("5. Soft delete record");
        Console.WriteLine("6. Hard delete record");
        Console.WriteLine("7. Generate report");
        Console.WriteLine("8. Exit");
        Console.WriteLine("========================================");
    }

    private static void SafeClear()
    {
        try
        {
            Console.Clear();
        }
        catch (IOException)
        {
            Console.WriteLine();
        }
    }

    private void AddRecord()
    {
        Console.WriteLine("\nAdd Event Registration");
        var record = new EventRegistrationRecord
        {
            RecordId = _repository.GetNextId(),
            ParticipantName = PromptRequired("Participant name"),
            Email = PromptRequired("Email"),
            EventName = PromptRequired("Event name"),
            TicketType = PromptRequired("Ticket type (Regular/VIP/Student)"),
            RegistrationDate = PromptDate("Registration date (yyyy-MM-dd)"),
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now,
            IsActive = true
        };

        var errors = _validator.Validate(record);
        if (errors.Count > 0)
        {
            PrintErrors(errors);
            _auditLogger.Log("Error", $"Add failed validation for ID {record.RecordId}.");
            return;
        }

        record.RefreshChecksum();
        _repository.Add(record);
        Console.WriteLine($"Record added successfully. ID: {record.RecordId}");
        _auditLogger.Log("Add", $"Added record {record.RecordId} for {record.ParticipantName}.");
    }

    private void ViewRecords()
    {
        var records = _repository.GetAllActive();
        _auditLogger.Log("Read", "Viewed active records.");
        PrintRecords(records);
    }

    private void SearchRecords()
    {
        Console.WriteLine("\nSearch by:");
        Console.WriteLine("1. Participant name");
        Console.WriteLine("2. Email");
        Console.WriteLine("3. Event name");
        Console.WriteLine("4. Ticket type");
        Console.Write("Choose a field: ");
        var field = Console.ReadLine()?.Trim();
        Console.Write("Search text: ");
        var text = Console.ReadLine() ?? string.Empty;

        var records = _repository.GetAllActive().Where(r => field switch
        {
            "1" => Contains(r.ParticipantName, text),
            "2" => Contains(r.Email, text),
            "3" => Contains(r.EventName, text),
            "4" => Contains(r.TicketType, text),
            _ => false
        }).ToList();

        if (field is not ("1" or "2" or "3" or "4"))
        {
            Console.WriteLine("Invalid search field.");
            _auditLogger.Log("Error", $"Invalid search field: {field}");
            return;
        }

        _auditLogger.Log("Read", $"Searched records using field {field} and text '{text}'.");
        PrintRecords(records);
    }

    private void UpdateRecord()
    {
        var id = PromptInt("\nRecord ID to update");
        var record = _repository.FindById(id);
        if (record is null || !record.IsActive)
        {
            Console.WriteLine("Active record not found.");
            _auditLogger.Log("Error", $"Update failed. Record {id} not found.");
            return;
        }

        Console.WriteLine("Leave a field blank to keep the current value.");
        record.ParticipantName = PromptOptional("Participant name", record.ParticipantName);
        record.Email = PromptOptional("Email", record.Email);
        record.EventName = PromptOptional("Event name", record.EventName);
        record.TicketType = PromptOptional("Ticket type", record.TicketType);
        record.RegistrationDate = PromptOptionalDate("Registration date (yyyy-MM-dd)", record.RegistrationDate);
        record.UpdatedAt = DateTime.Now;

        var errors = _validator.Validate(record);
        if (errors.Count > 0)
        {
            PrintErrors(errors);
            _auditLogger.Log("Error", $"Update failed validation for record {id}.");
            return;
        }

        record.RefreshChecksum();
        _repository.Update(record);
        Console.WriteLine("Record updated successfully.");
        _auditLogger.Log("Update", $"Updated record {id}.");
    }

    private void SoftDeleteRecord()
    {
        var id = PromptInt("\nRecord ID to soft delete");
        var record = _repository.FindById(id);
        if (record is null || !record.IsActive)
        {
            Console.WriteLine("Active record not found.");
            _auditLogger.Log("Error", $"Soft delete failed. Record {id} not found.");
            return;
        }

        record.IsActive = false;
        record.UpdatedAt = DateTime.Now;
        record.RefreshChecksum();
        _repository.Update(record);
        Console.WriteLine("Record marked inactive.");
        _auditLogger.Log("Delete", $"Soft deleted record {id}.");
    }

    private void HardDeleteRecord()
    {
        var id = PromptInt("\nRecord ID to hard delete");
        Console.Write("This permanently removes the record. Type YES to continue: ");
        if (Console.ReadLine() != "YES")
        {
            Console.WriteLine("Hard delete cancelled.");
            return;
        }

        if (_repository.HardDelete(id))
        {
            Console.WriteLine("Record permanently deleted.");
            _auditLogger.Log("Delete", $"Hard deleted record {id}.");
        }
        else
        {
            Console.WriteLine("Record not found.");
            _auditLogger.Log("Error", $"Hard delete failed. Record {id} not found.");
        }
    }

    private void GenerateReport()
    {
        var path = _reportGenerator.GenerateEventSummary(_repository.GetAll());
        Console.WriteLine($"Report generated: {path}");
    }

    private static bool Contains(string source, string value) =>
        source.Contains(value, StringComparison.OrdinalIgnoreCase);

    private static string PromptRequired(string label)
    {
        while (true)
        {
            Console.Write($"{label}: ");
            var value = Console.ReadLine()?.Trim() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }

            Console.WriteLine($"{label} is required.");
        }
    }

    private static string PromptOptional(string label, string current)
    {
        Console.Write($"{label} [{current}]: ");
        var value = Console.ReadLine()?.Trim();
        return string.IsNullOrWhiteSpace(value) ? current : value;
    }

    private static DateTime PromptDate(string label)
    {
        while (true)
        {
            Console.Write($"{label}: ");
            if (DateTime.TryParse(Console.ReadLine(), out var date))
            {
                return date.Date;
            }

            Console.WriteLine("Please enter a valid date.");
        }
    }

    private static DateTime PromptOptionalDate(string label, DateTime current)
    {
        Console.Write($"{label} [{current:yyyy-MM-dd}]: ");
        var value = Console.ReadLine();
        if (string.IsNullOrWhiteSpace(value))
        {
            return current;
        }

        return DateTime.TryParse(value, out var date) ? date.Date : current;
    }

    private static int PromptInt(string label)
    {
        while (true)
        {
            Console.Write($"{label}: ");
            if (int.TryParse(Console.ReadLine(), out var id) && id > 0)
            {
                return id;
            }

            Console.WriteLine("Please enter a valid positive number.");
        }
    }

    private static void PrintRecords(IReadOnlyList<EventRegistrationRecord> records)
    {
        if (records.Count == 0)
        {
            Console.WriteLine("No records found.");
            return;
        }

        Console.WriteLine();
        Console.WriteLine("ID | Name | Email | Event | Ticket | Registration Date | Active");
        Console.WriteLine(new string('-', 90));
        foreach (var r in records)
        {
            Console.WriteLine($"{r.RecordId} | {r.ParticipantName} | {r.Email} | {r.EventName} | {r.TicketType} | {r.RegistrationDate:yyyy-MM-dd} | {r.IsActive}");
        }
    }

    private static void PrintErrors(IEnumerable<string> errors)
    {
        Console.WriteLine("Record was not saved:");
        foreach (var error in errors)
        {
            Console.WriteLine($"- {error}");
        }
    }
}

public sealed class EventRegistrationRecord
{
    public int RecordId { get; set; }
    public string ParticipantName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string EventName { get; set; } = string.Empty;
    public string TicketType { get; set; } = string.Empty;
    public DateTime RegistrationDate { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public bool IsActive { get; set; }
    public string Checksum { get; set; } = string.Empty;

    public void RefreshChecksum()
    {
        Checksum = ComputeChecksum();
    }

    public bool HasValidChecksum()
    {
        return Checksum == ComputeChecksum();
    }

    public string ToStorageLine()
    {
        var values = new[]
        {
            RecordId.ToString(),
            ParticipantName,
            Email,
            EventName,
            TicketType,
            RegistrationDate.ToString("O"),
            CreatedAt.ToString("O"),
            UpdatedAt.ToString("O"),
            IsActive.ToString(),
            Checksum
        };

        return string.Join('|', values.Select(Escape));
    }

    public static bool TryFromStorageLine(string line, out EventRegistrationRecord? record)
    {
        record = null;
        var parts = SplitEscaped(line);
        if (parts.Count != 10 ||
            !int.TryParse(parts[0], out var id) ||
            !DateTime.TryParse(parts[5], out var registrationDate) ||
            !DateTime.TryParse(parts[6], out var createdAt) ||
            !DateTime.TryParse(parts[7], out var updatedAt) ||
            !bool.TryParse(parts[8], out var isActive))
        {
            return false;
        }

        record = new EventRegistrationRecord
        {
            RecordId = id,
            ParticipantName = parts[1],
            Email = parts[2],
            EventName = parts[3],
            TicketType = parts[4],
            RegistrationDate = registrationDate,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt,
            IsActive = isActive,
            Checksum = parts[9]
        };
        return true;
    }

    private string ComputeChecksum()
    {
        var raw = $"{RecordId}|{ParticipantName}|{Email}|{EventName}|{TicketType}|{RegistrationDate:O}|{CreatedAt:O}|{UpdatedAt:O}|{IsActive}";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(bytes);
    }

    private static string Escape(string value) =>
        value.Replace("\\", "\\\\").Replace("|", "\\p").Replace("\r", "\\r").Replace("\n", "\\n");

    private static List<string> SplitEscaped(string line)
    {
        var values = new List<string>();
        var current = new StringBuilder();
        var escaping = false;

        foreach (var ch in line)
        {
            if (escaping)
            {
                current.Append(ch switch
                {
                    'p' => '|',
                    'r' => '\r',
                    'n' => '\n',
                    '\\' => '\\',
                    _ => ch
                });
                escaping = false;
            }
            else if (ch == '\\')
            {
                escaping = true;
            }
            else if (ch == '|')
            {
                values.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(ch);
            }
        }

        if (escaping)
        {
            current.Append('\\');
        }

        values.Add(current.ToString());
        return values;
    }
}

public sealed class Validator
{
    private static readonly HashSet<string> AllowedTicketTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Regular",
        "VIP",
        "Student"
    };

    public List<string> Validate(EventRegistrationRecord record)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(record.ParticipantName) || record.ParticipantName.Length < 2)
        {
            errors.Add("Participant name must have at least 2 characters.");
        }

        if (!record.Email.Contains('@') || !record.Email.Contains('.') || record.Email.Contains(' '))
        {
            errors.Add("Email must be a valid email-like value.");
        }

        if (string.IsNullOrWhiteSpace(record.EventName) || record.EventName.Length < 3)
        {
            errors.Add("Event name must have at least 3 characters.");
        }

        if (!AllowedTicketTypes.Contains(record.TicketType))
        {
            errors.Add("Ticket type must be Regular, VIP, or Student.");
        }

        if (record.RegistrationDate.Date < DateTime.Today.AddYears(-1) ||
            record.RegistrationDate.Date > DateTime.Today.AddYears(2))
        {
            errors.Add("Registration date must be within one year in the past and two years in the future.");
        }

        return errors;
    }
}

public sealed class FileRepository
{
    private readonly StoragePaths _paths;
    private readonly AuditLogger _auditLogger;

    public FileRepository(StoragePaths paths, AuditLogger auditLogger)
    {
        _paths = paths;
        _auditLogger = auditLogger;
    }

    public void InitializeStorage()
    {
        Directory.CreateDirectory(_paths.DataDirectory);
        Directory.CreateDirectory(_paths.LogDirectory);
        Directory.CreateDirectory(_paths.ReportDirectory);

        if (!File.Exists(_paths.RecordFile))
        {
            File.WriteAllText(_paths.RecordFile, string.Empty);
        }

        if (!File.Exists(_paths.AuditFile))
        {
            File.WriteAllText(_paths.AuditFile, string.Empty);
        }
    }

    public int GetNextId()
    {
        var records = GetAll();
        return records.Count == 0 ? 1 : records.Max(r => r.RecordId) + 1;
    }

    public List<EventRegistrationRecord> GetAll()
    {
        InitializeStorage();
        var records = new List<EventRegistrationRecord>();
        var lineNumber = 0;

        foreach (var line in File.ReadLines(_paths.RecordFile))
        {
            lineNumber++;
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            if (!EventRegistrationRecord.TryFromStorageLine(line, out var record) || record is null)
            {
                _auditLogger.Log("Error", $"Malformed record at line {lineNumber}.");
                continue;
            }

            if (!record.HasValidChecksum())
            {
                _auditLogger.Log("Error", $"Checksum mismatch for record {record.RecordId}.");
                continue;
            }

            records.Add(record);
        }

        return records;
    }

    public List<EventRegistrationRecord> GetAllActive() =>
        GetAll().Where(r => r.IsActive).ToList();

    public EventRegistrationRecord? FindById(int id) =>
        GetAll().FirstOrDefault(r => r.RecordId == id);

    public void Add(EventRegistrationRecord record)
    {
        File.AppendAllLines(_paths.RecordFile, new[] { record.ToStorageLine() });
    }

    public void Update(EventRegistrationRecord updated)
    {
        var records = GetAll();
        var index = records.FindIndex(r => r.RecordId == updated.RecordId);
        if (index < 0)
        {
            throw new InvalidOperationException($"Record {updated.RecordId} does not exist.");
        }

        records[index] = updated;
        SaveAll(records);
    }

    public bool HardDelete(int id)
    {
        var records = GetAll();
        var removed = records.RemoveAll(r => r.RecordId == id) > 0;
        if (removed)
        {
            SaveAll(records);
        }

        return removed;
    }

    private void SaveAll(IEnumerable<EventRegistrationRecord> records)
    {
        File.WriteAllLines(_paths.RecordFile, records.Select(r => r.ToStorageLine()));
    }
}

public sealed class ReportGenerator
{
    private readonly StoragePaths _paths;
    private readonly AuditLogger _auditLogger;

    public ReportGenerator(StoragePaths paths, AuditLogger auditLogger)
    {
        _paths = paths;
        _auditLogger = auditLogger;
    }

    public string GenerateEventSummary(IReadOnlyList<EventRegistrationRecord> records)
    {
        Directory.CreateDirectory(_paths.ReportDirectory);
        var activeRecords = records.Where(r => r.IsActive).ToList();
        var reportPath = Path.Combine(_paths.ReportDirectory, $"event-summary-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        var lines = new List<string>
        {
            "EVENT REGISTRATION REPORT",
            $"Generated At: {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
            "Personalized Rule: Group active registrations by event and ticket type.",
            "",
            $"Total Records: {records.Count}",
            $"Active Records: {activeRecords.Count}",
            $"Inactive Records: {records.Count - activeRecords.Count}",
            ""
        };

        var byEvent = activeRecords
            .GroupBy(r => r.EventName, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key);

        foreach (var eventGroup in byEvent)
        {
            lines.Add($"Event: {eventGroup.Key}");
            lines.Add($"Registrations: {eventGroup.Count()}");

            foreach (var ticketGroup in eventGroup.GroupBy(r => r.TicketType).OrderBy(g => g.Key))
            {
                lines.Add($"  {ticketGroup.Key}: {ticketGroup.Count()}");
            }

            lines.Add("");
        }

        if (activeRecords.Count == 0)
        {
            lines.Add("No active registrations available.");
        }

        File.WriteAllLines(reportPath, lines);
        _auditLogger.Log("Report", $"Generated report {reportPath}.");
        return reportPath;
    }
}

public sealed class AuditLogger
{
    private readonly StoragePaths _paths;

    public AuditLogger(StoragePaths paths)
    {
        _paths = paths;
    }

    public void Log(string action, string details)
    {
        try
        {
            Directory.CreateDirectory(_paths.LogDirectory);
            var line = $"{DateTime.Now:O}|{action}|{details.Replace(Environment.NewLine, " ")}";
            File.AppendAllLines(_paths.AuditFile, new[] { line });
        }
        catch
        {
            Console.WriteLine("Warning: audit log could not be written.");
        }
    }
}

public sealed class StoragePaths
{
    public StoragePaths(string baseDirectory)
    {
        DataDirectory = Path.Combine(baseDirectory, "storage", "data");
        LogDirectory = Path.Combine(baseDirectory, "storage", "logs");
        ReportDirectory = Path.Combine(baseDirectory, "storage", "reports");
        RecordFile = Path.Combine(DataDirectory, "event_registrations.txt");
        AuditFile = Path.Combine(LogDirectory, "audit.log");
    }

    public string DataDirectory { get; }
    public string LogDirectory { get; }
    public string ReportDirectory { get; }
    public string RecordFile { get; }
    public string AuditFile { get; }
}
