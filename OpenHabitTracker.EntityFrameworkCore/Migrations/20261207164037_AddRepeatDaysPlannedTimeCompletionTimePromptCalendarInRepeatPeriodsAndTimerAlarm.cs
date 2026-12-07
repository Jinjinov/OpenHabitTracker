using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenHabitTracker.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class AddRepeatDaysPlannedTimeCompletionTimePromptCalendarInRepeatPeriodsAndTimerAlarm : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "PausedAt",
                table: "Times",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CompletionTimePrompt",
                table: "Settings",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "ShowLargeCalendarInRepeatPeriod",
                table: "Settings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "ShowSmallCalendarInRepeatPeriod",
                table: "Settings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "TimerAlarm",
                table: "Settings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "TimerDim",
                table: "Settings",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "TimerRingSeconds",
                table: "Settings",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "PausedAt",
                table: "Contents",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "PlannedTime",
                table: "Contents",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RepeatMonthDays",
                table: "Contents",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RepeatMonthWeeks",
                table: "Contents",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RepeatMonths",
                table: "Contents",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RepeatWeekdays",
                table: "Contents",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PausedAt",
                table: "Times");

            migrationBuilder.DropColumn(
                name: "CompletionTimePrompt",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "ShowLargeCalendarInRepeatPeriod",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "ShowSmallCalendarInRepeatPeriod",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "TimerAlarm",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "TimerDim",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "TimerRingSeconds",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "PausedAt",
                table: "Contents");

            migrationBuilder.DropColumn(
                name: "PlannedTime",
                table: "Contents");

            migrationBuilder.DropColumn(
                name: "RepeatMonthDays",
                table: "Contents");

            migrationBuilder.DropColumn(
                name: "RepeatMonthWeeks",
                table: "Contents");

            migrationBuilder.DropColumn(
                name: "RepeatMonths",
                table: "Contents");

            migrationBuilder.DropColumn(
                name: "RepeatWeekdays",
                table: "Contents");
        }
    }
}
