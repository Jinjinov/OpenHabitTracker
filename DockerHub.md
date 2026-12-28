# OpenHabitTracker

https://openhabittracker.net

https://github.com/Jinjinov/OpenHabitTracker

Take notes, plan tasks, track habits

OpenHabitTracker is free and open source. The app has no ads, no trackers, no account, no subscriptions and no in-app purchases.

- All your data stays on your device, and syncs only to a server you run yourself
- Available on Windows, Linux, Android, iOS, macOS, as a web app, and self-hosted
- Localized to English, German, Spanish, Slovenian, French, Portuguese, Italian, Japanese, Chinese, Korean, Dutch, Danish, Norwegian, Swedish, Finnish, Polish, Czech, Slovak, Croatian, Serbian

<br>

Key features:

- Markdown notes, rendered in the list so reading one costs no clicks
- Tasks with a planned date and time, a duration, a checklist and a timer
- Habits measured by how overdue they are rather than by an unbroken streak: a habit with a 10 day interval that is 2 days overdue reads 120%
- Habits on the days you choose: Monday and Thursday, the 1st and the 15th, the last Friday of the month, or a date of the year
- Timers for tasks and habits that can ring when they end and dim the screen while they run
- Categories and priorities across notes, tasks and habits
- Templates: ready-made habits, and tasks with checklists, to pick from
- Notifications in the native apps and the web app: a daily summary of the tasks that are due, the habits meant for that day and the habits that are overdue, and a reminder before the planned time of a task or a habit
- Import and export JSON, YAML, TSV and Markdown, plus import from Google Keep (a Google Takeout ZIP), Loop Habit Tracker, HabitNow, Habitica and Habitify
- 26 themes with dark and light mode, and a custom theme from your own CSS file
- Full keyboard navigation and screen reader support

<br>

Search, filter and sort:

- Control what the list shows with search, date, category, priority, status and sort
- Planned dates and done dates filtered separately, each before, on, after or not on a date you pick
- Date filters take a fixed date or a number of days from today, worked out when the query runs, so a saved filter never goes stale
- Filter habits by how overdue they are, with a lower bound, an upper bound, or both
- Turn the done-date filter around to see what you have not done in a period
- Eleven sort keys, chosen separately for notes, tasks and habits
- Search reads note text and checklist items, not only titles

<br>

Statistics and charts:

- Weekly statistics beside each list: habits on track, due soon and overdue, tasks done and overdue with the time spent, notes created and updated
- Charts for every habit, whether it is counted in repetitions, time or quantity:
  - Progress toward the target for today, this week, this month, this quarter and this year
  - History by day, week, month, quarter or year
  - A continuous calendar with no breaks between months
  - The ten longest streaks
  - How much gets done on each weekday, month by month

<br>

Customization:

- Almost everything on screen can be turned on or off: which page and which sidebar open at start, what each row shows, which calendars appear, how the filters are drawn, and how tightly the lists are packed
- Some of them add or remove whole blocks from a habit, so the same habit is either a short form or a full statistics page
- A background color to tell your notes, tasks and habits apart at a glance
- Settings are saved, synced, and included in JSON and YAML backups

<br>

OpenHabitTracker Blazor WASM:
- https://pwa.openhabittracker.net
- all data is saved on your device

<br>

OpenHabitTracker Blazor Server:
- host your own Docker image
- all data is saved on your server

<br>

## This Docker image contains OpenHabitTracker Blazor Server app for one person or a household.

Set the administrator's username and password with environment variables:

.env
```
APPSETTINGS_USERNAME=admin
APPSETTINGS_EMAIL=admin@admin.com
APPSETTINGS_PASSWORD=admin
APPSETTINGS_JWT_SECRET=your-extremely-strong-secret-key
```

Replace `your-extremely-strong-secret-key` in Windows terminal:

```
[System.Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
```

Replace `your-extremely-strong-secret-key` in Linux / macOS terminal:

```
openssl rand -base64 32
```

docker-compose.yml
```
services:
  openhabittracker:
    image: jinjinov/openhabittracker:latest
    ports:
      - "5050:8080"
    environment:
      - AppSettings__UserName=${APPSETTINGS_USERNAME}
      - AppSettings__Email=${APPSETTINGS_EMAIL}
      - AppSettings__Password=${APPSETTINGS_PASSWORD}
      - AppSettings__JwtSecret=${APPSETTINGS_JWT_SECRET}
      - TZ=Europe/Berlin # replace with your timezone
    volumes:
      - ./.OpenHabitTracker:/app/.OpenHabitTracker
```

Timezone strings: [List of tz database time zones](https://en.wikipedia.org/wiki/List_of_tz_database_time_zones) (TZ identifier column).

The default port is `5050`. You can change it to `80` to avoid typing the port in the address, or to any other free port if `5050` is already in use - update the port in `docker-compose.yml` accordingly.

Logs are at http://localhost:5050/watchdog and ask for the username and password from `.env`.

After you login at http://localhost:5050/login with the account from `.env` you can use the same browser tab to access:
- OpenAPI json: http://localhost:5050/openapi/v1.json
- OpenAPI UI: http://localhost:5050/scalar/v1

## Accounts for a household

The account from `.env` is the administrator, and its password is the one in `.env`.

### Add a person

1. Log in at http://localhost:5050/login with the account from `.env`
2. Open the menu and click **Account**
3. Under **Create account**, enter a username, an email and an initial password, then click **Create account**

### Change a password

Every account (except the administrator's) changes its own password on the **Account** page in a browser, or on the **Sync** page of a native app after logging in.

The administrator changes `APPSETTINGS_PASSWORD` in `.env` and runs `docker-compose up -d`.

### Reset a forgotten password

1. Log in at http://localhost:5050/login with the account from `.env`
2. Open the menu and click **Account**
3. Under **Reset password**, choose the account, enter a new password, then click **Reset password**

Five wrong passwords lock an account for five minutes, and a reset unlocks it.

## Sync desktop or mobile app with Docker

### Run the Docker container

Choose the platform where you want to host the OpenHabitTracker server:

#### Docker Desktop

1. Open Docker Desktop and make sure it shows **Engine running**
2. Open a terminal in the folder containing your `.env` and `docker-compose.yml`
3. Run: `docker-compose up -d`
4. Open `http://localhost:5050/login` in a browser to confirm the server is running
5. Find this machine's IP address:
   - Windows: `ipconfig`
   - Mac / Linux: `ifconfig`

<br>

#### Linux server

1. SSH into your server
2. Install Docker: `sudo apt update && sudo apt install -y docker.io docker-compose`
3. Open a terminal in the folder containing your `.env` and `docker-compose.yml`
4. Run: `docker-compose up -d`
5. Find the server IP: `ifconfig`

<br>

#### Synology NAS

1. Open **Package Center** and install **Container Manager**
2. Open **File Station**, create the folder `docker/openhabittracker`, and inside it the folder `.OpenHabitTracker`
3. Open **Container Manager** → **Project** → **Create**
4. Set the project name to `openhabittracker` and the path to the `docker/openhabittracker` folder
5. Choose **Create docker-compose.yml** and paste the `docker-compose.yml` content, replacing `${APPSETTINGS_...}` placeholders with your actual values
6. Click **Next** → **Done** — the container starts automatically
7. Find your NAS IP: **Control Panel** → **Network** → **Network Interface**

<br>

### Enable sync in OpenHabitTracker

1. Open OpenHabitTracker on your device
2. Open the menu and click **Sync**
3. Enter the **Address**: `http://` + the IP from your scenario above + `:5050` or whichever port you chose (omit the port entirely if you chose `80`)
4. Enter your **Username** and **Password**
5. Check **Remember me** to stay logged in across app restarts
6. Click **Log in**
