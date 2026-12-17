using CsvHelper;
using OpenHabitTracker.App;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Models;

namespace OpenHabitTracker.Backup.File;

public partial class TsvImportExport(ClientState clientState)
{
    private readonly ClientState _clientState = clientState;

    // A field that holds a tab, a quote or a line break is written in quotes, so it cannot shift the columns.
    private readonly CsvWriterOptions _writerOptions = new() { Separator = '\t' };

    private readonly CsvReaderOptions _readerOptions = new() { Separator = '\t' };

    public async Task<string> GetDataExportFileString()
    {
        UserImportExportData userData = await _clientState.GetUserData();

        List<Record> records = [];

        foreach (CategoryModel category in userData.Categories)
        {
            if (category.Notes.Count > 0)
            {
                foreach (NoteModel note in category.Notes.Where(x => !x.IsDeleted))
                {
                    foreach (string line in note.Content.Replace("\r", "").Split('\n'))
                    {
                        records.Add(new Record
                        {
                            ContentType = ContentType.Note,
                            Category = category.Title,
                            Title = note.Title,
                            Content = line,
                            Priority = note.Priority,
                            Id = note.Id
                        });
                    }
                }
            }
            if (category.Tasks.Count > 0)
            {
                foreach (TaskModel task in category.Tasks.Where(x => !x.IsDeleted))
                {
                    if (task.Items?.Count > 0)
                    {
                        foreach (ItemModel item in task.Items)
                        {
                            records.Add(new Record
                            {
                                ContentType = ContentType.Task,
                                Category = category.Title,
                                Title = task.Title,
                                Content = item.Title,
                                Priority = task.Priority,
                                PlannedAt = task.PlannedAt,
                                Duration = task.Duration,
                                Id = task.Id
                            });
                        }
                    }
                    else
                    {
                        records.Add(new Record
                        {
                            ContentType = ContentType.Task,
                            Category = category.Title,
                            Title = task.Title,
                            Priority = task.Priority,
                            PlannedAt = task.PlannedAt,
                            Duration = task.Duration,
                            Id = task.Id
                        });
                    }
                }
            }
            if (category.Habits.Count > 0)
            {
                foreach (HabitModel habit in category.Habits.Where(x => !x.IsDeleted))
                {
                    if (habit.Items?.Count > 0)
                    {
                        foreach (ItemModel item in habit.Items)
                        {
                            records.Add(new Record
                            {
                                ContentType = ContentType.Habit,
                                Category = category.Title,
                                Title = habit.Title,
                                Content = item.Title,
                                Priority = habit.Priority,
                                RepeatCount = habit.RepeatCount,
                                RepeatInterval = habit.RepeatInterval,
                                RepeatPeriod = habit.RepeatPeriod,
                                Duration = habit.Duration,
                                DisplayMetric = habit.DisplayMetric,
                                TargetQuantity = habit.TargetQuantity,
                                Id = habit.Id
                            });
                        }
                    }
                    else
                    {
                        records.Add(new Record
                        {
                            ContentType = ContentType.Habit,
                            Category = category.Title,
                            Title = habit.Title,
                            Priority = habit.Priority,
                            RepeatCount = habit.RepeatCount,
                            RepeatInterval = habit.RepeatInterval,
                            RepeatPeriod = habit.RepeatPeriod,
                            Duration = habit.Duration,
                            DisplayMetric = habit.DisplayMetric,
                            TargetQuantity = habit.TargetQuantity,
                            Id = habit.Id
                        });
                    }
                }
            }
        }

        using StringWriter stringWriter = new();

        using (CsvWriter csvWriter = CsvWriter.Create(stringWriter, _writerOptions))
        {
            csvWriter.WriteRecords(records);
        }

        return stringWriter.ToString();
    }

    public async Task<List<CategoryModel>> ReadDataFile(Stream stream)
    {
        List<CategoryModel> categories = [];

        // The rows of one note, task or habit share its Id.
        Dictionary<(string Category, ContentType ContentType, long Id), ContentModel> modelsById = [];

        using StreamReader reader = new(stream);

        using CsvReader csv = CsvReader.Create(reader, _readerOptions);

        await csv.ReadHeaderAsync();

        if (!csv.TryValidateHeader<Record>(out IReadOnlyList<string> missingColumns))
            throw new InvalidDataException($"The file has no column for {string.Join(", ", missingColumns)}");

        // Microsoft.AspNetCore.Components.Forms
        // internal sealed class BrowserFileStream : Stream
        // public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("Synchronous reads are not supported.");

        IAsyncEnumerable<Record> records = csv.GetRecordsAsync<Record>();

        DateTime now = DateTime.Now;

        await foreach (Record record in records)
        {
            if (categories.FirstOrDefault(x => x.Title == record.Category) is not CategoryModel category)
            {
                category = new() { Title = record.Category };

                categories.Add(category);
            }

            (string, ContentType, long) key = (record.Category, record.ContentType, record.Id);

            ContentModel? existing = modelsById.GetValueOrDefault(key);

            ItemsModel? items = null;

            if (record.ContentType == ContentType.Note)
            {
                if (existing is not NoteModel note)
                {
                    note = new()
                    {
                        Title = record.Title,
                        Priority = record.Priority,
                        Content = record.Content,

                        CreatedAt = now,
                        UpdatedAt = now
                    };

                    category.Notes.Add(note);
                    modelsById[key] = note;
                }
                else
                {
                    note.Content += "\n" + record.Content;
                }

                continue;
            }
            else if (record.ContentType == ContentType.Task)
            {
                if (existing is not TaskModel task)
                {
                    task = new()
                    {
                        Title = record.Title,
                        Priority = record.Priority,
                        PlannedAt = record.PlannedAt,
                        Duration = record.Duration,

                        CreatedAt = now,
                        UpdatedAt = now
                    };

                    category.Tasks.Add(task);
                    modelsById[key] = task;
                }

                items = task;
            }
            else if (record.ContentType == ContentType.Habit)
            {
                if (existing is not HabitModel habit)
                {
                    habit = new()
                    {
                        Title = record.Title,
                        Priority = record.Priority,
                        RepeatCount = record.RepeatCount ?? 1,
                        RepeatInterval = record.RepeatInterval ?? 1,
                        RepeatPeriod = record.RepeatPeriod ?? 0,
                        Duration = record.Duration,
                        DisplayMetric = record.DisplayMetric ?? DisplayMetric.Repetitions,
                        TargetQuantity = record.TargetQuantity ?? 1,

                        CreatedAt = now,
                        UpdatedAt = now
                    };

                    category.Habits.Add(habit);
                    modelsById[key] = habit;
                }

                items = habit;
            }

            if (items is not null && !string.IsNullOrEmpty(record.Content))
            {
                items.Items ??= [];

                ItemModel item = new() { Title = record.Content };

                items.Items.Add(item);
            }
        }

        return categories;
    }

    [CsvRecord]
    internal partial class Record
    {
        public ContentType ContentType { get; set; }
        public string Category { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public Priority Priority { get; set; }
        // With the seconds: an imported duration can have them, and a planned date without a time is stored as 23:59:59.
        [CsvFormat("HH:mm:ss")]
        public TimeOnly? Duration { get; set; }
        [CsvFormat("yyyy-MM-dd HH:mm:ss")]
        public DateTime? PlannedAt { get; set; }
        public int? RepeatCount { get; set; }
        public int? RepeatInterval { get; set; }
        public Period? RepeatPeriod { get; set; }
        public DisplayMetric? DisplayMetric { get; set; }
        public double? TargetQuantity { get; set; }
        public long Id { get; set; }
    }
}
