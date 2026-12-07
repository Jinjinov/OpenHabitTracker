using OpenHabitTracker.Data.Entities;
using OpenHabitTracker.Data.Models;

namespace OpenHabitTracker.Data;

public static class ModelToEntity
{
    public static CategoryEntity ToEntity(this CategoryModel model)
    {
        CategoryEntity entity = new();
        model.CopyToEntity(entity);
        return entity;
    }

    public static void CopyToEntity(this CategoryModel model, CategoryEntity entity)
    {
        entity.Id = model.Id;
        entity.UserId = model.UserId;
        entity.Title = model.Title;
        entity.IsCollapsed = model.IsCollapsed;
        entity.CompletionRule = model.CompletionRule;
    }

    public static HabitEntity ToEntity(this HabitModel model)
    {
        HabitEntity entity = new();
        model.CopyToEntity(entity);
        return entity;
    }

    public static void CopyToEntity(this HabitModel model, HabitEntity entity)
    {
        entity.Id = model.Id;
        entity.CategoryId = model.CategoryId;
        entity.Priority = model.Priority;
        entity.IsDeleted = model.IsDeleted;
        entity.Title = model.Title;
        entity.Color = model.Color;
        entity.CreatedAt = model.CreatedAt;
        entity.UpdatedAt = model.UpdatedAt;

        entity.RepeatCount = model.RepeatCount;
        entity.RepeatInterval = model.RepeatInterval;
        entity.RepeatPeriod = model.RepeatPeriod;
        entity.DisplayMetric = model.DisplayMetric;
        entity.TargetQuantity = model.TargetQuantity;
        entity.Duration = model.Duration;
        entity.LastTimeDoneAt = model.LastTimeDoneAt;
        entity.StartAt = model.StartAt;
        entity.RepeatWeekdays = model.RepeatWeekdays;
        entity.RepeatMonthDays = model.RepeatMonthDays;
        entity.RepeatMonthWeeks = model.RepeatMonthWeeks;
        entity.RepeatMonths = model.RepeatMonths;
        entity.PlannedTime = model.PlannedTime;
    }

    public static ItemEntity ToEntity(this ItemModel model)
    {
        ItemEntity entity = new();
        model.CopyToEntity(entity);
        return entity;
    }

    public static void CopyToEntity(this ItemModel model, ItemEntity entity)
    {
        entity.Id = model.Id;
        entity.ParentId = model.ParentId;
        entity.Title = model.Title;
        entity.DoneAt = model.DoneAt;
    }

    public static NoteEntity ToEntity(this NoteModel model)
    {
        NoteEntity entity = new();
        model.CopyToEntity(entity);
        return entity;
    }

    public static void CopyToEntity(this NoteModel model, NoteEntity entity)
    {
        entity.Id = model.Id;
        entity.CategoryId = model.CategoryId;
        entity.Priority = model.Priority;
        entity.IsDeleted = model.IsDeleted;
        entity.Title = model.Title;
        entity.Color = model.Color;
        entity.CreatedAt = model.CreatedAt;
        entity.UpdatedAt = model.UpdatedAt;

        entity.Content = model.Content;
    }

    public static PriorityEntity ToEntity(this PriorityModel model)
    {
        PriorityEntity entity = new();
        model.CopyToEntity(entity);
        return entity;
    }

    public static void CopyToEntity(this PriorityModel model, PriorityEntity entity)
    {
        entity.Id = model.Id;
        entity.Title = model.Title;
    }

    public static UserEntity ToEntity(this UserModel model)
    {
        UserEntity entity = new();
        model.CopyToEntity(entity);
        return entity;
    }

    public static void CopyToEntity(this UserModel model, UserEntity entity)
    {
        entity.Id = model.Id;
        entity.UserName = model.UserName;
        entity.Email = model.Email;
        entity.PasswordHash = model.PasswordHash;
        entity.LastChangeAt = model.LastChangeAt;
    }

    public static SettingsEntity ToEntity(this SettingsModel model)
    {
        SettingsEntity entity = new();
        model.CopyToEntity(entity);
        return entity;
    }

    public static void CopyToEntity(this SettingsModel model, SettingsEntity entity)
    {
        entity.Id = model.Id;
        entity.UserId = model.UserId;
        entity.IsDarkMode = model.IsDarkMode;
        entity.Theme = model.Theme;
        entity.StartPage = model.StartPage;
        entity.StartSidebar = model.StartSidebar;
        entity.Culture = model.Culture;
        entity.FirstDayOfWeek = model.FirstDayOfWeek;
        entity.DateFormat = model.DateFormat;
        entity.TimeFormat = model.TimeFormat;
        entity.SelectedRatio = model.SelectedRatio;
        entity.BaseUrl = model.BaseUrl;
        entity.Username = model.Username;
        entity.RefreshToken = model.RefreshToken;
        entity.RememberMe = model.RememberMe;
        entity.ShowHelp = model.ShowHelp;
        entity.UncheckAllItemsOnHabitDone = model.UncheckAllItemsOnHabitDone;
        entity.CompletionTimePrompt = model.CompletionTimePrompt;
        entity.TimerAlarm = model.TimerAlarm;
        entity.TimerDim = model.TimerDim;
        entity.TimerRingSeconds = model.TimerRingSeconds;
        entity.ShowPriorityDropdown = model.ShowPriorityDropdown;
        entity.ShowItemList = model.ShowItemList;
        entity.ShowSmallCalendar = model.ShowSmallCalendar;
        entity.MaxSmallCalendarDays = model.MaxSmallCalendarDays;
        entity.ShowSmallCalendarInRepeatPeriod = model.ShowSmallCalendarInRepeatPeriod;
        entity.ShowLargeCalendar = model.ShowLargeCalendar;
        entity.ShowLargeCalendarInRepeatPeriod = model.ShowLargeCalendarInRepeatPeriod;
        entity.ShowHabitStatistics = model.ShowHabitStatistics;
        entity.ShowHabitCharts = model.ShowHabitCharts;
        entity.ShowCategory = model.ShowCategory;
        entity.ShowColor = model.ShowColor;
        entity.ShowCreatedUpdated = model.ShowCreatedUpdated;
        entity.InsertTabsInNoteContent = model.InsertTabsInNoteContent;
        entity.DisplayNoteContentAsMarkdown = model.DisplayNoteContentAsMarkdown;
        entity.ShowGroupedByCategory = model.ShowGroupedByCategory;
        entity.ShowLastTimeDone = model.ShowLastTimeDone;
        entity.HideCompletedTasks = model.HideCompletedTasks;
        entity.ShowOnlyOverSelectedRatioMin = model.ShowOnlyOverSelectedRatioMin;
        entity.ShowOnlyUnderSelectedRatioMax = model.ShowOnlyUnderSelectedRatioMax;
        entity.SelectedRatioMin = model.SelectedRatioMin;
        entity.SelectedRatioMax = model.SelectedRatioMax;
        entity.PlannedFromDayOffset = model.PlannedFromDayOffset;
        entity.PlannedToDayOffset = model.PlannedToDayOffset;
        entity.DoneFromDayOffset = model.DoneFromDayOffset;
        entity.DoneToDayOffset = model.DoneToDayOffset;
        entity.ShowDoneInRange = model.ShowDoneInRange;
        entity.HorizontalMargin = model.HorizontalMargin;
        entity.VerticalMargin = model.VerticalMargin;
        entity.NotificationTime = model.NotificationTime;
        entity.NotificationLeadMinutes = model.NotificationLeadMinutes;
        entity.NotificationContent = model.NotificationContent;
        entity.NotificationMinimumPriority = model.NotificationMinimumPriority;
        entity.NotificationHabitThreshold = model.NotificationHabitThreshold;
        entity.NotificationIncludeOverdueTasks = model.NotificationIncludeOverdueTasks;
        entity.CategoryFilterDisplay = model.CategoryFilterDisplay;
        entity.PriorityFilterDisplay = model.PriorityFilterDisplay;
        entity.SelectedCategoryId = model.SelectedCategoryId;
        entity.SelectedPriority = model.SelectedPriority;
        entity.HiddenCategoryIds = model.HiddenCategoryIds;
        entity.ShowPriority = model.ShowPriority;
        entity.FoldSection = model.FoldSection;
        entity.SortBy = model.SortBy;
    }

    public static TaskEntity ToEntity(this TaskModel model)
    {
        TaskEntity entity = new();
        model.CopyToEntity(entity);
        return entity;
    }

    public static void CopyToEntity(this TaskModel model, TaskEntity entity)
    {
        entity.Id = model.Id;
        entity.CategoryId = model.CategoryId;
        entity.Priority = model.Priority;
        entity.IsDeleted = model.IsDeleted;
        entity.Title = model.Title;
        entity.Color = model.Color;
        entity.CreatedAt = model.CreatedAt;
        entity.UpdatedAt = model.UpdatedAt;

        entity.StartedAt = model.StartedAt;
        entity.CompletedAt = model.CompletedAt;
        entity.PausedAt = model.PausedAt;
        entity.PlannedAt = model.PlannedAt;
        entity.Duration = model.Duration;
    }

    public static TimeEntity ToEntity(this TimeModel model)
    {
        TimeEntity entity = new();
        model.CopyToEntity(entity);
        return entity;
    }

    public static void CopyToEntity(this TimeModel model, TimeEntity entity)
    {
        entity.Id = model.Id;
        entity.HabitId = model.HabitId;
        entity.StartedAt = model.StartedAt;
        entity.CompletedAt = model.CompletedAt;
        entity.PausedAt = model.PausedAt;
        entity.Quantity = model.Quantity;
    }
}
