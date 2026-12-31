# 1.2.9 - Jan, 2027

- Improved the sidebar, the habit calendar and the choice of repeat days on very narrow screens
- Fixed the Start page and Start sidebar settings sometimes showing nothing
- Fixed the habit calendar still ending on yesterday after midnight
- Fixed the current streak not ending after midnight
- Fixed online sync erasing text while it is typed
- Fixed the habit calendar cutting off today after turning the phone or resizing the window
- Fixed the app no longer opening after its first start or an update was interrupted

# 1.2.8 - Dec 28, 2026

- Added a custom theme from your own CSS file, with stable class names for theme authors
- Added scrolling to the top on a status bar tap in the iOS app
- Improved calendar colors of weekly, monthly and yearly habits
- Improved error messages, now in every language
- Fixed tasks without a planned date sorting first
- Fixed trashed items in the TSV and Markdown exports
- Fixed a short beep at the first tap after opening the app

# 1.2.7 - Dec 12, 2026

- Added habits on chosen weekdays, days of the month and months of the year
- Added a time of day for habits, with a reminder before it
- Added asking for the time a habit was done when it is marked done
- Added calendars in weeks, months and years for weekly, monthly and yearly habits
- Added templates of ready-made habits and tasks to choose from
- Added an alarm when a timer ends, and screen dimming while it runs
- Improved import from Google Keep, Loop, HabitNow, Habitica and Habitify

# 1.2.6 - Nov 11, 2026

- Added multiple user accounts with separate data on the self-hosted server
- Added import from Loop, HabitNow, Habitica and Habitify
- Added decimal quantities in habits
- Added date format and time format settings
- Improved app start speed and online sync login speed
- Fixed dates and times ignoring the device's regional format
- Fixed a crash in the Linux version when opening the web inspector
- Fixed online sync not connecting until restart when the app was opened with no connection

# 1.2.5 - Sep 9, 2026

- Added habit statistics charts: target, history, calendar, best streaks and frequency
- Added a daily summary notification of what is due
- Added a reminder notification before a task's planned time
- Added an icon that shows when online sync is not working
- Fixed online sync giving up until restart after the server became unreachable
- Fixed weekly statistics missing on the start page until something changed
- Fixed the end of a page being hidden behind the navigation bar on phones

# 1.2.4 - Aug 8, 2026

- Added relative date range filters for planned and done dates
- Added separate planned date and planned time for tasks
- Added window position and size persistence in desktop versions
- Added a Windows installer with automatic updates
- Fixed guided tour
- Fixed notes / tasks / habits appearing twice in grouped view after import

# 1.2.3 - Jul 7, 2026

- Added "Max days in small calendar" setting
- Added in-app review prompt
- Fixed long titles overflowing in Notes, Tasks, Habits
- Fixed focus issues in macOS, iOS
- Fixed NVIDIA issues in Flatpak
- Added icon in Snap

# 1.2.2 - May 25, 2026

- Added current and best streak in habits
- Added three habit display modes: Repetitions, Time, Quantity

# 1.2.1 - Apr 4, 2026

- Added habit start date
- Added "under x%" habit interval ratio filter
- Added Shift+Tab and multi-line Tab
- Added GET query endpoints with URL filter parameters (Docker/Web API)
- Fixed new note / task / habit with category appearing twice in grouped view
- Fixed collapse toggle not refreshing sibling pages in Home
- Fixed Add new habit in PWA

# 1.2.0 - Mar 30, 2026

- Fixed DB migration hang

# 1.1.9 - Mar 29, 2026

- Fixed Edit note

# 1.1.8 - Mar 27, 2026

- Added category-grouped view for notes, tasks, habits
- Added "and / or" completion rule per category
- Added completion status per category group
- Added last done time per category group
- Added arrow key navigation for the guided tour
- Fixed Empty trash
- Fixed Rename category

# 1.1.7 - Mar 21, 2026

- Added weekly recap / stats for notes, tasks, habits
- Added arrow key navigation for the menu
- Added arrow key navigation for the calendar
- Added focus management
- Improved keyboard navigation
- Fixed app icon in Linux

# 1.1.6 - Mar 14, 2026

- Added 16 new languages: French, Portuguese, Italian, Japanese, Chinese, Korean, Dutch, Danish, Norwegian, Swedish, Finnish, Polish, Slovak, Czech, Croatian, Serbian
- Improved accessibility: navigation landmarks, ARIA labels, keyboard navigation
- Fixed Google Keep import
- Fixed date comparison bug
- Fixed login session expiring on Docker VM suspension

# 1.1.5 - Feb 14, 2026

- Replaced "X" with "Close"
- Search icon is now a toggle
- Increased default vertical margin
- Use background color for the whole note / task / habit
- Added "Show priority" setting
- Added "Show habit statistics" setting
- Added "Show category" setting
- Increased Notes / Tasks / Habits font size
- Fixed a bug where priority was not displayed properly
- Fixed a bug where there was not enough room for the small calendar
- Fixed a bug where the keyboard covered text input on Android
- Use Gnome 49 in Flatpack

# 1.1.4 - Oct 27, 2025

- Fixed Flatpak and Snapcraft folder permissions
- Fixed updating From and To time in Habit

# 1.1.3 - Apr 4, 2025

- Setting to hide completed tasks
- Improved filters

# 1.1.2 - Mar 3, 2025

- Replaced help with a guided tour
- Added a Docker image for online sync

# 1.1.1 - Feb 4, 2025

- Fixed export of items with no category

# 1.1.0 - Jan 7, 2025

- Display a welcome note instead of examples when user opens the app for the first time
- Added a lot of new icons
- Completely new Help screen

# 1.0.9 - Jan 2, 2025

- Added new settings
- Improved top bar and menu
- Organized UI
- Added more icons

# 1.0.8 - Dec 23, 2024

- Fixed localization bug
- Improved Search, Filter, Sort

# 1.0.7 - Sep 23, 2024

- Fixed import and export for notes, tasks, habits without a category
- Fixed TSV export
- Fixed YAML export
- Added import and export in Linux

# 1.0.6 - Sep 15, 2024

- Set default title color
- Add blockquote and table support in a note
- Edit started and completed times in a task
- List done times for selected day in a habit
- Edit done times in a habit

# 1.0.5 - Sep 8, 2024

- New, better examples
- Clicking on Menu closes it if it is open
- Title bar Notes, Tasks, Habits have different background when selected
- Selecting Notes, Tasks, Habits form the menu closes the menu on phones
- Changed Duration control from time picker to dropdown
- Added Vertical space setting for the space between Notes, Tasks, Habits
- Close button X in now always in the top right corner

# 1.0.4 - Aug 30, 2024

- Added "Pause timer" and "Reset timer"

# 1.0.0 - Aug 24, 2024

- Initial version
