using System;

namespace OrbitDesktop
{
    internal static class FocusSessionTests
    {
        private static int assertions;
        private static void Check(bool condition, string message)
        {
            assertions++;
            if (!condition) throw new Exception(message);
        }

        public static int Main()
        {
            var utc = new DateTime(2026, 11, 13, 9, 0, 0, DateTimeKind.Utc);
            var local = new DateTime(2026, 11, 13, 17, 0, 0);
            var session = new FocusSession(local);
            session.StartFocus(25, utc, local);
            Check(session.Remaining(utc.AddMinutes(5)) == TimeSpan.FromMinutes(20), "Deadline countdown");
            session.Pause(utc.AddMinutes(5));
            Check(session.Remaining(utc.AddHours(2)) == TimeSpan.FromMinutes(20), "Pause freezes remaining time");
            Check(session.Tick(utc.AddHours(2), local.AddHours(2)) == SessionKind.None, "Paused time cannot complete");
            session.Resume(utc.AddHours(2));
            Check(session.Tick(utc.AddHours(2).AddMinutes(19), local) == SessionKind.None, "Resume retains remaining time");
            Check(session.Tick(utc.AddHours(2).AddMinutes(20), local) == SessionKind.Focus, "Resume deadline completion");
            Check(session.CompletedRounds == 1 && session.CompletedMinutes == 25, "Only completed focus is counted");
            Check(session.Tick(utc.AddDays(1), local) == SessionKind.None && session.CompletedRounds == 1, "Completion emitted only once");

            session.StartFocus(15, utc, local);
            session.Stop();
            Check(session.CompletedRounds == 1, "Cancelled session not counted");
            session.StartBreak(utc, local);
            Check(session.Tick(utc.AddMinutes(6), local) == SessionKind.Break, "Break completion");
            Check(session.CompletedRounds == 1 && session.CompletedMinutes == 25, "Break does not inflate focus statistics");

            session.StartFocus(45, utc, local);
            Check(session.Tick(utc.AddHours(8), local) == SessionKind.Focus, "Sleep/wake catches expired deadline");
            Check(session.CompletedRounds == 2 && session.CompletedMinutes == 70, "Long session uses planned focus minutes");
            session.EnsureDate(local.AddDays(1));
            Check(session.CompletedRounds == 0 && session.CompletedMinutes == 0, "Statistics reset at local midnight");
            session.RestoreStatistics(local.Date, 4, 100, local.AddDays(1));
            Check(session.CompletedRounds == 0, "Stale persisted date cannot leak into today");

            bool rejected = false;
            try { session.StartFocus(0, utc, local); } catch (ArgumentOutOfRangeException) { rejected = true; }
            Check(rejected, "Invalid duration rejected");
            var nightUtc = new DateTime(2026,11,13,15,0,0,DateTimeKind.Utc);
            var nightLocal = new DateTime(2026,11,13,23,0,0);
            var night = new FocusSession(nightLocal);
            night.StartFocus(25,nightUtc,nightLocal);
            Check(night.Tick(nightUtc.AddHours(2),nightLocal.AddHours(2)) == SessionKind.Focus, "Late wake completion still emits once");
            Check(night.CompletedRounds == 0 && night.CompletedMinutes == 0, "Yesterday deadline cannot inflate today's statistics");
            Check(night.Tick(nightUtc.AddHours(3),nightLocal.AddHours(3)) == SessionKind.None, "Cross-date late notification is not repeated");
            var midnight = new FocusSession(nightLocal);
            midnight.StartFocus(90,nightUtc,nightLocal);
            Check(midnight.Tick(nightUtc.AddHours(2),nightLocal.AddHours(2)) == SessionKind.Focus && midnight.CompletedMinutes == 90, "Deadline after midnight counts on completion day");
            Console.WriteLine("PASS: " + assertions + " clock/statistics assertions");
            return 0;
        }
    }
}
