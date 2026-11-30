using OpenHabitTracker.Data;

namespace OpenHabitTracker.App;

// Ready-made habits and tasks. Every text is an English key, translated through IStringLocalizer<TemplateCatalog>,
// except the category titles, which are keys of the shared language files.
// Not static, because IStringLocalizer<T> takes it as its type argument.
public sealed class TemplateCatalog
{
    private const string EveryDay = "Every day";
    private const string TwiceADay = "Twice a day";
    private const string EveryWeek = "Every week";
    private const string TwiceAWeek = "Twice a week";
    private const string ThreeTimesAWeek = "3 times a week";
    private const string EveryTwoWeeks = "Every 2 weeks";
    private const string EveryMonth = "Every month";
    private const string EveryThreeMonths = "Every 3 months";
    private const string EverySixMonths = "Every 6 months";
    private const string EveryYear = "Every year";

    private static HabitTemplate Daily(string title, int count = 1, int minutes = 0, double targetQuantity = 0) =>
        new(title, count switch { 1 => EveryDay, 2 => TwiceADay, _ => throw new ArgumentOutOfRangeException(nameof(count)) }, count, 1, Period.Day, Duration: Minutes(minutes), TargetQuantity: Target(targetQuantity));

    private static HabitTemplate Weekly(string title, int count = 1, int interval = 1, int minutes = 0) =>
        new(title, (count, interval) switch { (1, 1) => EveryWeek, (2, 1) => TwiceAWeek, (3, 1) => ThreeTimesAWeek, (1, 2) => EveryTwoWeeks, _ => throw new ArgumentOutOfRangeException(nameof(count)) }, count, interval, Period.Week, Duration: Minutes(minutes));

    private static HabitTemplate Monthly(string title, int interval = 1) =>
        new(title, interval switch { 1 => EveryMonth, 3 => EveryThreeMonths, 6 => EverySixMonths, _ => throw new ArgumentOutOfRangeException(nameof(interval)) }, 1, interval, Period.Month);

    private static TimeOnly? Minutes(int minutes) => minutes == 0 ? null : TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(minutes));

    private static double? Target(double targetQuantity) => targetQuantity == 0 ? null : targetQuantity;

    public static IReadOnlyList<TemplateCategory> Categories { get; } =
    [
        new("Health",
            [
                Daily("Drink water (glasses)", targetQuantity: 8),
                Daily("Brush teeth", count: 2),
                Daily("Take vitamins"),
                Daily("Go to bed on time"),
                Daily("Eat fruit and vegetables (portions)", targetQuantity: 5),
                Monthly("Dental checkup", interval: 6),
                Monthly("Replace toothbrush", interval: 3)
            ],
            [
                new("Prepare for a doctor's visit", ["Write down the symptoms", "List the medicines", "Write down the questions", "Insurance card"])
            ]),
        new("Sports",
            [
                Daily("Take a walk", minutes: 30),
                Daily("Stretch", minutes: 10),
                new("Strength training", "Mon, Wed, Fri", 3, 1, Period.Week, Weekdays: Weekdays.Monday | Weekdays.Wednesday | Weekdays.Friday, Duration: Minutes(45)),
                Weekly("Run", count: 2, minutes: 30),
                Weekly("Yoga", count: 2, minutes: 30),
                Weekly("Swim", minutes: 30)
            ],
            [
                new("Pack for a day hike", ["Water", "Snacks", "Rain jacket", "Map", "First aid kit", "Headlamp"])
            ]),
        new("Mind",
            [
                Daily("Meditate", minutes: 10),
                Daily("Read", minutes: 20),
                Daily("Write in a journal"),
                Daily("Learn a language", minutes: 15),
                Weekly("Practice an instrument", count: 3, minutes: 30),
                new("A day without screens", "Every Sunday", 1, 1, Period.Week, Weekdays: Weekdays.Sunday)
            ],
            []),
        new("Household",
            [
                Weekly("Vacuum"),
                Weekly("Clean the bathroom"),
                Weekly("Water the plants", count: 2),
                Weekly("Change bed sheets", interval: 2),
                Monthly("Clean the fridge"),
                Monthly("Test smoke detectors", interval: 6),
                new("Service the heating", EveryYear, 1, 1, Period.Year)
            ],
            [
                new("Packing list", ["Passport", "Tickets", "Phone charger", "Medicine", "Toiletries", "Clothes"]),
                new("Before a trip", ["Empty the fridge", "Take out the trash", "Close the windows", "Lock the door"]),
                new("Check the car", ["Tire pressure", "Oil", "Coolant", "Washer fluid", "Lights", "Spare tire"]),
                new("Spring cleaning", ["Wash the windows", "Clean the oven", "Defrost the freezer", "Clean behind the furniture", "Sort out the closet"]),
                new("Secure online accounts", ["Change reused passwords", "Turn on two-factor login", "Save the backup codes", "Update the recovery email", "Remove old devices"]),
                new("Emergency kit", ["Drinking water", "Canned food", "Flashlight", "Batteries", "First aid kit", "Copies of documents"])
            ]),
        new("Work",
            [
                Daily("Plan the day"),
                Daily("Clear the inbox"),
                new("Weekly review", "Every Friday", 1, 1, Period.Week, Weekdays: Weekdays.Friday),
                Monthly("Back up files")
            ],
            [
                new("Prepare a presentation", ["Define the message", "Make the slides", "Rehearse", "Test the equipment"])
            ]),
        new("Social",
            [
                Weekly("Call parents"),
                Weekly("Meet a friend", interval: 2)
            ],
            [
                new("Plan a party", ["Guest list", "Invitations", "Food and drinks", "Music"])
            ]),
        new("Finance",
            [
                new("Review the budget", "On the 1st of every month", 1, 1, Period.Month, MonthDays: 1),
                Monthly("Check subscriptions", interval: 6),
                new("File the tax return", EveryYear, 1, 1, Period.Year)
            ],
            [])
    ];
}

public sealed record TemplateCategory(string Title, IReadOnlyList<HabitTemplate> Habits, IReadOnlyList<TaskTemplate> Tasks);

// A habit with a duration counts time, one with a target quantity counts quantity, and any other counts repetitions.
// MonthDays holds day n of the month as bit n - 1, as the habit does.
public sealed record HabitTemplate(
    string Title,
    string Rule,
    int RepeatCount,
    int RepeatInterval,
    Period RepeatPeriod,
    Weekdays Weekdays = Weekdays.None,
    int MonthDays = 0,
    TimeOnly? Duration = null,
    double? TargetQuantity = null)
{
    public DisplayMetric DisplayMetric => Duration is not null ? DisplayMetric.Time : TargetQuantity is not null ? DisplayMetric.Quantity : DisplayMetric.Repetitions;
}

public sealed record TaskTemplate(string Title, IReadOnlyList<string> Items);
