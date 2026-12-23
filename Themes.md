# Custom themes

A custom theme is one CSS file that restyles OpenHabitTracker, beside the 26 built-in themes.
[ExampleTheme.css](ExampleTheme.css) is a complete one to start from: "Rounded", by [ike-sudo404](https://github.com/ike-sudo404), with rounded rows, round calendar days and labels above the fields.

## Use a theme

- **Data** → **Import** a `.css` file: the app keeps it as the custom theme, picks **custom** in **Settings** → **Theme**, and applies it.
- **Data** → **Load example custom theme** does the same with `ExampleTheme.css`.
- There is one custom theme, and importing or loading another replaces it.
- Picking another theme in **Settings** turns the custom theme off, and **custom** stays in the list to pick again.

The theme is kept apart from your data, so JSON and YAML backups do not hold it and **Delete all data** keeps it.
On a new device, import the `.css` file again.

While the app is logged in to a server, it shows the server's theme, which is one theme for every account on that server.

## How a theme applies

The default Bootstrap theme stays loaded, and the custom theme is added after the app's own `app.css`, so a theme holds only the rules it changes.
A rule of the theme wins over a rule of `app.css` with the same specificity, because it comes later.

Two kinds of rules carry `!important`, so a theme that overrides them needs `!important` too:

- `app.css` squares the corners of buttons, fields, input groups and list groups.
- Bootstrap's utility classes, such as `.bg-transparent`, `.rounded-0` and `.border-0`, set their property with `!important`.

Dark mode sets `data-bs-theme="dark"` or `data-bs-theme="light"` on the page, so a theme styles both `[data-bs-theme=dark]` and `[data-bs-theme=light]`.

A theme can build on one of the built-in themes by importing it in its first line, with the name the theme list shows:

```css
@import url("_content/OpenHabitTracker.Blazor/bootstrap/darkly/bootstrap.min.css");
```

The imported theme comes after `app.css`, so its font replaces the app's `html, body` font.
A theme that wants the app's font sets it again:

```css
html, body { font-family: 'Helvetica Neue', Helvetica, Arial, sans-serif; }
```

The dialog that asks for the completion time sits inside `oht-detail` and `oht-detail-frame`.
A `transform` or a `filter` on either of them makes it the box of that dialog, which then shrinks into the detail instead of covering the window.

## Classes

Every class a theme can rely on starts with `oht-`.
A class is never renamed, and it goes away only with its element.

A part class names what an element is, and a state class names a fact about its data, so a theme combines them: `.oht-cell.oht-done`.

### Layout and panels

- `oht-nav`: the top navigation row.
- `oht-main`: the main area.
- `oht-sidebar`: the sidebar, with `oht-sidebar-header` on its title row.
- `oht-list-stats`: the statistics beside a list, with `oht-habits-stats`, `oht-tasks-stats` or `oht-notes-stats`.
- `oht-completion-dialog`: the dialog that asks for the completion time.

### Lists of notes, tasks and habits

- `oht-page-header`: the heading row of the page.
- `oht-add-new`: the Add new button, and `oht-new-form` on the fields that replace it.
- `oht-group-header`: the fold button of a category.
- `oht-row`: one item of the list, with `oht-habit-row`, `oht-task-row` or `oht-note-row`.
- `oht-row-main`: the colored block inside the row.
- `oht-row-header`: the line of the title.
- `oht-priority`: the priority.
- `oht-title`: the title.
- `oht-status`: a habit's elapsed time and ratio.
- `oht-planned`: a task's planned date.
- `oht-done-button`: Mark as done.
- `oht-content`: a note's content.
- `oht-row-calendar`: a habit's small calendar.

A habit row has two shapes.
Where the list is at least 400 px wide, `oht-row-calendar` stands beside `oht-row-main`, both inside `oht-row`.
Where it is narrower, `oht-row-calendar` is the last child of `oht-row-main`.

### Details of a note, a task and a habit

- `oht-detail-frame`: the detail together with its Close row, the element to position Close against and to measure the detail's width on.
- `oht-detail`: the detail, with `oht-habit-detail`, `oht-task-detail` or `oht-note-detail`.
- `oht-detail-header`: the title row, with `oht-priority`, `oht-title`, `oht-done-button` and `oht-delete-button` in it.
- `oht-detail-close`: the Close row, and `oht-close-button` on its button.
- `oht-detail-calendar`: a habit's large calendar.
- `oht-field`: each row of settings, with its name:
  - habit: `oht-field-start`, `oht-field-repeat`, `oht-field-repeat-days`, `oht-field-planned`, `oht-field-duration`, `oht-field-display`, `oht-field-target`, `oht-field-timer`, `oht-field-category`, `oht-field-color`.
  - task: `oht-field-planned`, `oht-field-duration`, `oht-field-timer`, `oht-field-started`, `oht-field-completed`, `oht-field-category`, `oht-field-color`.
  - note: `oht-field-content`, `oht-field-category`, `oht-field-color`.
- `oht-field-label`: the label at the start of a field; the timer and the note's content have none.
- `oht-stat`: each block of statistics, with `oht-stat-streaks`, `oht-stat-time-spent`, `oht-stat-elapsed`, `oht-stat-repeat-interval`, `oht-stat-average-interval`, `oht-stat-ratio` or `oht-stat-completed`.
- `oht-chart`: each chart, with `oht-chart-target`, `oht-chart-history`, `oht-chart-year`, `oht-chart-streaks` or `oht-chart-frequency`.
- `oht-created-updated`: the created and updated dates.

The detail decides its own layout by its width rather than the window's, because from 1280 px it shares the window with the list:

```css
.oht-detail-frame { container-type: inline-size; }

@container (min-width: 800px) {
    .oht-detail { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); }
}
```

### Checklist

The checklist of a row and of a detail:

- `oht-items`: the checklist.
- `oht-item`: one item, with `oht-item-check` on its checkbox and `oht-item-title` on its title.
- `oht-new-item`: the form that adds an item.

### Calendar

The small calendar of a habit row and the large calendar of a habit detail:

- `oht-calendar`: the grid, with `oht-calendar-small` or `oht-calendar-large`.
- `oht-calendar-nav`: the row of buttons above the large calendar.
- `oht-calendar-weekdays`: the row of weekday names, with `oht-weekday` on each.
- `oht-calendar-row`: a row of cells.
- `oht-cell`: a cell, with `oht-cell-day`, `oht-cell-week`, `oht-cell-month` or `oht-cell-year`.
- `oht-cell-date`: the date of a cell, and `oht-cell-value` on its count, time or quantity.
- `oht-calendar-count`: the minus and plus buttons below a selected cell.
- `oht-completion`: each row of the list of completions.

### States

- `oht-color-<name>`: the color the item was given, on `oht-row-main`, `oht-detail`, `oht-items` and `oht-new-form`.
  The names are `transparent`, `body`, `body-secondary`, `body-tertiary`, `primary`, `secondary`, `success`, `danger`, `warning`, `info`, `light` and `dark`.
- `oht-urgency-ok`, `oht-urgency-soon` or `oht-urgency-late`: how overdue a habit is, under 80%, from 80% and from 100%, on its `oht-row` and its `oht-status`.
- `oht-done`: a done task on its `oht-row`, its `oht-detail` and its `oht-done-button`, and a done `oht-item`.
- On `oht-cell`:
  - `oht-done`: the cell reached what the habit asks for.
  - `oht-partial`: the cell has completions short of that.
  - `oht-today`: today, or the current week, month or year.
  - `oht-selected`: the selected cell of the large calendar.
  - `oht-scheduled`: a day the habit is scheduled for.
  - `oht-weekend`: Saturday and Sunday.
  - `oht-outside`: a day outside the shown month, or a week or a month outside the shown year.
