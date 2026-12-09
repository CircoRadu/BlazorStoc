using BlazorStoc.Services;

namespace BlazorStoc.Modules.Tasks;

// Tasks given by an administrator to ONE user on a beneficiary (docs/PROPUNERE_TASKURI_BENEFICIAR.md). The records, the rules and the contracts of the module; the
// MariaDB implementation is MariaUserTaskRepository / MariaUserTaskFileStore, the circuit breaker is in GuardedTasks.cs.

public enum UserTaskStatus
{
    /// <summary>"În viitor": given, not started.</summary>
    Future = 1,
    /// <summary>"În lucru".</summary>
    InProgress = 2,
    /// <summary>"Finalizat": the only status that is not active.</summary>
    Done = 3
}

public enum UserTaskPriority
{
    /// <summary>"Scăzută" (white): the default, also for every task that existed before the priority was added.</summary>
    Low = 1,
    /// <summary>"Medie" (yellow).</summary>
    Medium = 2,
    /// <summary>"Ridicată" (reddish).</summary>
    High = 3
}

/// <summary>One line of the journal of a task.</summary>
public sealed record UserTaskHistoryEntry(DateTime TimestampUtc, string Actor, string Action, string Details);

public sealed class UserTaskOperationException(string message) : Exception(message);

/// <summary>A task with the names of its beneficiary and user. FileCount is the number of attached files.</summary>
public sealed record UserTask(int Id, int BeneficiaryId, string BeneficiaryName, int AssignedUserId, string AssignedUserName, bool AssignedUserActive,
    string Title, string Description, UserTaskStatus Status, DateOnly? DueDate, DateTime CreatedUtc, string CreatedBy,
    DateTime? AcceptedUtc, string? AcceptedBy, DateTime? FinishedUtc, long Version, int FileCount, UserTaskPriority Priority = UserTaskPriority.Low, string ProgressNote = "", int SortOrder = 0)
{
    /// <summary>Every task that is not finished is active.</summary>
    public bool IsActive => Status != UserTaskStatus.Done;
    /// <summary>False while the user did not take the task over: a new or moved task (shown on a red background).</summary>
    public bool IsAccepted => AcceptedUtc is not null;
}

/// <summary>The columns the tables of tasks can be ordered by (None = the default order of the table).</summary>
public enum TaskSortKey { None, Created, Due, Priority }

public static class TaskSort
{
    /// <summary>The tasks ordered by the column; a task without a deadline always goes last when ordering by the deadline. None keeps the order given.</summary>
    public static IReadOnlyList<UserTask> Apply(IEnumerable<UserTask> tasks, TaskSortKey key, bool descending)
    {
        switch (key)
        {
            case TaskSortKey.Created:
                return [.. descending ? tasks.OrderByDescending(task => task.CreatedUtc) : tasks.OrderBy(task => task.CreatedUtc)];
            case TaskSortKey.Priority:
                return [.. (descending ? tasks.OrderByDescending(task => (int)task.Priority) : tasks.OrderBy(task => (int)task.Priority)).ThenByDescending(task => task.CreatedUtc)];
            case TaskSortKey.Due:
                var dated = tasks.Where(task => task.DueDate is not null);
                var undated = tasks.Where(task => task.DueDate is null);
                return [.. (descending ? dated.OrderByDescending(task => task.DueDate) : dated.OrderBy(task => task.DueDate)), .. undated];
            default:
                return [.. tasks];
        }
    }

    /// <summary>The next state of a header: a new column starts ascending, a second click descending, a third click goes back to the default order.</summary>
    public static (TaskSortKey Key, bool Descending) Next(TaskSortKey current, bool descending, TaskSortKey clicked) =>
        current != clicked ? (clicked, false) : !descending ? (clicked, true) : (TaskSortKey.None, false);
}

/// <summary>A user a task can be given to.</summary>
public sealed record UserTaskUser(int Id, string Username, string DisplayName, bool IsActive)
{
    public string Name => DisplayName.Trim().Length > 0 ? DisplayName.Trim() : Username;
}

public sealed class UserTaskInput
{
    public int BeneficiaryId { get; set; }
    public int AssignedUserId { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public UserTaskStatus Status { get; set; } = UserTaskStatus.Future;
    public DateOnly? DueDate { get; set; }
    public UserTaskPriority Priority { get; set; } = UserTaskPriority.Low;

    public static UserTaskInput From(UserTask task) => new()
    {
        BeneficiaryId = task.BeneficiaryId, AssignedUserId = task.AssignedUserId, Title = task.Title, Description = task.Description,
        Status = task.Status, DueDate = task.DueDate, Priority = task.Priority
    };

    /// <summary>The input cleaned (text trimmed); throws <see cref="UserTaskOperationException"/> for the first problem.</summary>
    public UserTaskInput Validated()
    {
        if (UserTaskRules.ValidationError(this) is { } error) throw new UserTaskOperationException(error);
        return new()
        {
            BeneficiaryId = BeneficiaryId, AssignedUserId = AssignedUserId, Title = Title.Trim(), Description = Description.Trim(), Status = Status, DueDate = DueDate, Priority = Priority
        };
    }
}

/// <summary>What needs the attention of a user about a task: not taken over yet, past its deadline, or close to it.</summary>
public sealed record UserTaskAlert(UserTask Task, bool NotAccepted, bool Overdue, bool DueSoon, int? DaysLeft);

public static class UserTaskRules
{
    public const int TitleMaxLength = 150, DescriptionMaxLength = 4000, NoteMaxLength = 4000, DefaultWarningDays = 3, MaxWarningDays = 60;
    public const string ConcurrentMessage = "Taskul s-a schimbat între timp. Actualizează lista.";
    public const string SettingWarningDays = "warning_days";

    /// <summary>One line of the journal of a task as a sentence: what happened and who did it (the date is shown beside it).</summary>
    public static string HistoryText(UserTaskHistoryEntry entry)
    {
        var who = entry.Actor.Trim().Length == 0 ? "necunoscut" : entry.Actor;
        var details = entry.Details;
        switch (entry.Action)
        {
            case AuditActions.CreateUserTask: return $"Creat de {who}";
            case AuditActions.AcceptUserTask: return $"Preluat de {who}";
            case AuditActions.ChangeUserTaskStatus:
                return details.EndsWith("→ " + StatusLabel(UserTaskStatus.Done), StringComparison.Ordinal) ? $"Finalizat de {who}"
                    : details.StartsWith("Stare: " + StatusLabel(UserTaskStatus.Done), StringComparison.Ordinal) ? $"Redeschis de {who} ({details})" : $"Stare schimbată de {who} ({details})";
            case AuditActions.EditUserTask: return $"Titlu sau descriere modificate de {who}: {details}";
            case AuditActions.EditUserTaskNote: return $"Stadiu modificat de {who}: {details}";
            case AuditActions.EditUserTaskDueDate: return $"Termen modificat de {who}: {details}";
            case AuditActions.EditUserTaskPriority: return $"Prioritate modificată de {who}: {details}";
            case AuditActions.MoveUserTask: return $"Mutat la alt utilizator de {who}: {details}";
            case AuditActions.ReorderUserTasks: return $"Ordine schimbată de {who}: {details}";
            case AuditActions.AddUserTaskFile: return $"Fișier adăugat de {who}: {details}";
            case AuditActions.DeleteUserTaskFile: return $"Fișier șters de {who}: {details}";
            default: return $"{entry.Action} — {who}" + (details.Length > 0 ? $": {details}" : "");
        }
    }

    public static string StatusLabel(UserTaskStatus status) => status switch
    {
        UserTaskStatus.Future => "În viitor",
        UserTaskStatus.InProgress => "În lucru",
        UserTaskStatus.Done => "Finalizat",
        _ => ""
    };

    public static string PriorityLabel(UserTaskPriority priority) => priority switch
    {
        UserTaskPriority.Low => "Scăzută",
        UserTaskPriority.Medium => "Medie",
        UserTaskPriority.High => "Ridicată",
        _ => ""
    };

    /// <summary>The css class of a priority (the colors: high reddish, medium yellow, low white).</summary>
    public static string PriorityClass(UserTaskPriority priority) => priority switch { UserTaskPriority.High => "prio-high", UserTaskPriority.Medium => "prio-medium", _ => "prio-low" };

    public static readonly IReadOnlyList<UserTaskPriority> Priorities = [UserTaskPriority.Low, UserTaskPriority.Medium, UserTaskPriority.High];

    public static readonly IReadOnlyList<UserTaskStatus> Statuses = [UserTaskStatus.Future, UserTaskStatus.InProgress, UserTaskStatus.Done];

    public static string? ValidationError(UserTaskInput input)
    {
        if (input.BeneficiaryId <= 0) return "Alege beneficiarul.";
        if (input.AssignedUserId <= 0) return "Alege utilizatorul căruia îi este dat taskul.";
        var title = input.Title.Trim();
        if (title.Length == 0) return "Titlul este obligatoriu.";
        if (title.Length > TitleMaxLength) return $"Titlul poate avea cel mult {TitleMaxLength} de caractere.";
        var description = input.Description.Trim();
        if (description.Length == 0) return "Descrierea este obligatorie.";
        if (description.Length > DescriptionMaxLength) return $"Descrierea poate avea cel mult {DescriptionMaxLength} de caractere.";
        if (!Enum.IsDefined(input.Status)) return "Starea taskului nu este validă.";
        if (!Enum.IsDefined(input.Priority)) return "Prioritatea taskului nu este validă.";
        return null;
    }

    public static string WarningDaysError(int days) =>
        days < 1 || days > MaxWarningDays ? $"Numărul de zile trebuie să fie între 1 și {MaxWarningDays}." : "";

    public static void CheckCurrent(long currentVersion, UserTask original)
    {
        if (currentVersion != original.Version) throw new UserTaskOperationException(ConcurrentMessage);
    }

    /// <summary>
    /// The tasks of a user that need attention on the given day: the unfinished ones not taken over, past their deadline, or due within <paramref name="warningDays"/> days.
    /// Overdue first (the oldest deadline first), then the ones not taken over (the newest first), then the ones due soon (the nearest first).
    /// </summary>
    public static IReadOnlyList<UserTaskAlert> Alerts(IEnumerable<UserTask> tasks, DateOnly today, int warningDays) =>
        [.. tasks.Where(task => task.IsActive)
            .Select(task =>
            {
                int? days = task.DueDate is { } due ? due.DayNumber - today.DayNumber : null;
                return new UserTaskAlert(task, !task.IsAccepted, days < 0, days >= 0 && days <= warningDays, days);
            })
            .Where(alert => alert.NotAccepted || alert.Overdue || alert.DueSoon)
            .OrderBy(alert => alert.Overdue ? 0 : alert.NotAccepted ? 1 : 2)
            .ThenBy(alert => alert.Overdue || alert.DueSoon ? alert.DaysLeft : 0)
            .ThenByDescending(alert => alert.Task.CreatedUtc)];

    public static string DueText(DateOnly? due) => due is { } value ? StockMovementRules.DisplayDate(value) : "—";

    public static string Target(UserTask task) => $"#{task.Id} · {task.Title} · {task.BeneficiaryName}";

    /// <summary>The fields of a task for the journal (creation and deletion).</summary>
    public static string Identification(UserTask task) => AuditDetails.Identification(
        ("Beneficiar", task.BeneficiaryName), ("Utilizator", task.AssignedUserName), ("Titlu", task.Title), ("Prioritate", PriorityLabel(task.Priority)), ("Stare", StatusLabel(task.Status)),
        ("Termen", DueText(task.DueDate)), ("Descriere", task.Description));
}

/// <summary>The files of a task may be of any type (unlike the other attached files). A type the application knows (image, PDF, Word, Excel, text) is kept as sniffed from the bytes; any other is stored as
/// "application/octet-stream" and is only ever downloaded, never shown inline.</summary>
public static class UserTaskFileRules
{
    public const string Unknown = "application/octet-stream";

    private static readonly HashSet<string> InlineTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/png", "image/webp", "image/gif", "application/pdf", "text/plain", "text/csv"
    };

    public static string ContentType(byte[] content, string declaredContentType, string fileName)
    {
        if (content.Length == 0) throw new UserTaskOperationException("Fișierul este gol.");
        if (content.LongLength > EntityFileRules.MaximumBytes) throw new UserTaskOperationException("Fișierul poate avea cel mult 20 MB.");
        try { return EntityFileRules.DetectContentType(content, declaredContentType, fileName); }
        catch (WorkPointOperationException) { return Unknown; }
    }

    /// <summary>True for the types the browser may display inside the application (the rest is offered for download only).</summary>
    public static bool CanShowInline(string contentType) => InlineTypes.Contains(contentType);
}

public interface IUserTaskRepository
{
    /// <summary>Every task (taskuri.view), the newest first.</summary>
    Task<IReadOnlyList<UserTask>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UserTask>> GetForBeneficiaryAsync(int beneficiaryId, CancellationToken cancellationToken = default);
    /// <summary>The tasks addressed to the signed-in user (no permission key needed).</summary>
    Task<IReadOnlyList<UserTask>> GetMineAsync(CancellationToken cancellationToken = default);
    /// <summary>One task; null when it does not exist or is not addressed to the signed-in user and the user lacks taskuri.view.</summary>
    Task<UserTask?> GetAsync(int id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UserTaskUser>> GetAssignableUsersAsync(CancellationToken cancellationToken = default);
    Task<UserTask> CreateAsync(UserTaskInput input, CancellationToken cancellationToken = default);
    /// <summary>Changes title, description, deadline, status and user (the beneficiary stays); moving the task to another user makes it "not taken over" again.</summary>
    Task<UserTask> UpdateAsync(UserTask original, UserTaskInput input, CancellationToken cancellationToken = default);
    Task DeleteAsync(UserTask original, string reason, CancellationToken cancellationToken = default);
    /// <summary>The user of the task, or whoever holds taskuri.edit. The user changing the status takes the task over too.</summary>
    Task<UserTask> SetStatusAsync(UserTask original, UserTaskStatus status, CancellationToken cancellationToken = default);
    /// <summary>The user of the task takes it over (the red background goes away).</summary>
    Task<UserTask> AcceptAsync(UserTask original, CancellationToken cancellationToken = default);
    /// <summary>Days before a deadline from which the user is warned (global setting, default 3); any signed-in user may read it.</summary>
    Task<int> GetWarningDaysAsync(CancellationToken cancellationToken = default);
    Task SetWarningDaysAsync(int days, CancellationToken cancellationToken = default);
    /// <summary>The stage / working notes of the task: the user of the task or whoever holds taskuri.edit writes them, also after the task is finished. The user changing them takes the task over too.</summary>
    Task<UserTask> SetNoteAsync(UserTask original, string note, CancellationToken cancellationToken = default);
    /// <summary>Moves an active task to a position (1 = first) of the list of its user (taskuri.edit); the others move along.</summary>
    Task MoveInListAsync(UserTask task, int newPosition, CancellationToken cancellationToken = default);
    /// <summary>The journal of one task (who created, took over, changed or finished it and when), oldest first; the user of the task and whoever holds taskuri.view read it.</summary>
    Task<IReadOnlyList<UserTaskHistoryEntry>> GetHistoryAsync(int taskId, CancellationToken cancellationToken = default);
}

public interface IUserTaskFiles
{
    Task<IReadOnlyList<EntityFile>> GetAsync(int taskId, CancellationToken cancellationToken = default);
    Task<EntityFileContent?> GetContentAsync(int fileId, CancellationToken cancellationToken = default);
    Task<EntityFile> AddAsync(int taskId, string originalName, string declaredContentType, byte[] content, CancellationToken cancellationToken = default);
    /// <summary>The user of the task deletes only the files they uploaded; whoever holds taskuri.edit deletes any.</summary>
    Task DeleteAsync(int fileId, CancellationToken cancellationToken = default);
}
