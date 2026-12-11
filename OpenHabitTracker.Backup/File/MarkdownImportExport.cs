using OpenHabitTracker.App;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Models;
using System.Text;

namespace OpenHabitTracker.Backup.File;

public class MarkdownImportExport(ClientState clientState)
{
    private readonly ClientState _clientState = clientState;

    public async Task<string> GetDataExportFileString()
    {
        UserImportExportData userData = await _clientState.GetUserData();

        StringBuilder stringBuilder = new();

        foreach (CategoryModel category in userData.Categories)
        {
            stringBuilder.AppendLine($"# {category.Title}");
            stringBuilder.AppendLine();

            foreach (NoteModel note in category.Notes.Where(x => !x.IsDeleted))
            {
                stringBuilder.AppendLine($"## {note.Title}");
                stringBuilder.AppendLine();

                stringBuilder.AppendLine(note.Content.Replace("\n", "\n\n"));
                stringBuilder.AppendLine();
            }

            foreach (TaskModel task in category.Tasks.Where(x => !x.IsDeleted))
            {
                stringBuilder.AppendLine($"## {task.Title}");
                stringBuilder.AppendLine();

                if (task.Items is not null)
                {
                    foreach (ItemModel item in task.Items)
                    {
                        stringBuilder.AppendLine($"- {item.Title}");
                    }

                    if (task.Items.Count > 0)
                        stringBuilder.AppendLine();
                }
            }

            foreach (HabitModel habit in category.Habits.Where(x => !x.IsDeleted))
            {
                stringBuilder.AppendLine($"## {habit.Title}");
                stringBuilder.AppendLine();

                if (habit.Items is not null)
                {
                    foreach (ItemModel item in habit.Items)
                    {
                        stringBuilder.AppendLine($"- {item.Title}");
                    }

                    if (habit.Items.Count > 0)
                        stringBuilder.AppendLine();
                }
            }
        }

        return stringBuilder.ToString();
    }

    public async Task<List<CategoryModel>> ReadDataFile(Stream stream)
    {
        using StreamReader streamReader = new(stream);

        string content = await streamReader.ReadToEndAsync();

        using StringReader stringReader = new(content);

        List<CategoryModel> categories = [];

        CategoryModel category = new();
        NoteModel? note = null;
        TaskModel? task = null;
        //HabitModel? habit = null;
        string? newTitle = null;

        string? line;
        while ((line = stringReader.ReadLine()) is not null)
        {
            if (string.IsNullOrEmpty(line))
                continue;

            if (line.StartsWith("# "))
            {
                category = new() { Title = line[2..] };

                categories.Add(category);

                continue;
            }

            if (line.StartsWith("## "))
            {
                newTitle = line[3..];
                continue;
            }

            if (newTitle is not null)
            {
                if (line.StartsWith("- "))
                {
                    task = new() { Title = newTitle };
                    category.Tasks.Add(task);

                    note = null;
                    //habit = null;
                }
                else
                {
                    note = new() { Title = newTitle };
                    category.Notes.Add(note);

                    task = null;
                    //habit = null;
                }

                newTitle = null;
            }

            if (task is not null)
            {
                if (line.StartsWith("- "))
                {
                    task.Items ??= [];

                    ItemModel item = new() { Title = line[2..] };
                    task.Items.Add(item);
                }
            }

            if (note is not null)
            {
                if (!string.IsNullOrEmpty(note.Content))
                    note.Content += "\n";

                note.Content += line;
            }
        }

        return categories;
    }
}
