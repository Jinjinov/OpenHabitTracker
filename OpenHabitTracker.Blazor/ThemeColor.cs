namespace OpenHabitTracker.Blazor;

public static class ThemeColor
{
    // An item stores its color as the Bootstrap class the color picker offers, and a theme reads it by this name instead.
    public static string ClassOf(string? color) => color switch
    {
        "bg-transparent" => "oht-color-transparent",
        "bg-body" => "oht-color-body",
        "bg-body-secondary" => "oht-color-body-secondary",
        "bg-body-tertiary" => "oht-color-body-tertiary",
        "bg-primary-subtle" => "oht-color-primary",
        "bg-secondary-subtle" => "oht-color-secondary",
        "bg-success-subtle" => "oht-color-success",
        "bg-danger-subtle" => "oht-color-danger",
        "bg-warning-subtle" => "oht-color-warning",
        "bg-info-subtle" => "oht-color-info",
        "bg-light-subtle" => "oht-color-light",
        "bg-dark-subtle" => "oht-color-dark",
        _ => ""
    };
}
