using System;

namespace OrbitDesktop
{
    public enum SessionKind { None, Focus, Break }

    // Wall-clock deadlines keep a suspended computer from silently extending a session.
    public sealed class FocusSession
    {
        public SessionKind Kind { get; private set; }
        public bool IsPaused { get; private set; }
        public DateTime StatisticsDate { get; private set; }
        public int CompletedRounds { get; private set; }
        public int CompletedMinutes { get; private set; }
        private DateTime deadlineUtc;
        private TimeSpan pausedRemaining;
        private int focusMinutes;

        public FocusSession(DateTime localNow) { StatisticsDate = localNow.Date; }

        public void RestoreStatistics(DateTime date, int rounds, int minutes, DateTime localNow)
        {
            StatisticsDate = date.Date;
            CompletedRounds = Math.Max(0, rounds);
            CompletedMinutes = Math.Max(0, minutes);
            EnsureDate(localNow);
        }

        public bool EnsureDate(DateTime localNow)
        {
            if (StatisticsDate == localNow.Date) return false;
            StatisticsDate = localNow.Date;
            CompletedRounds = CompletedMinutes = 0;
            return true;
        }

        public void StartFocus(int minutes, DateTime utcNow, DateTime localNow)
        {
            if (minutes < 1 || minutes > 240) throw new ArgumentOutOfRangeException("minutes");
            Start(SessionKind.Focus, minutes, utcNow, localNow);
            focusMinutes = minutes;
        }

        public void StartBreak(DateTime utcNow, DateTime localNow)
        {
            Start(SessionKind.Break, 5, utcNow, localNow);
        }

        private void Start(SessionKind kind, int minutes, DateTime utcNow, DateTime localNow)
        {
            if (Kind != SessionKind.None) throw new InvalidOperationException("End the current session first.");
            EnsureDate(localNow);
            Kind = kind;
            IsPaused = false;
            deadlineUtc = utcNow.AddMinutes(minutes);
        }

        public TimeSpan Remaining(DateTime utcNow)
        {
            if (Kind == SessionKind.None) return TimeSpan.Zero;
            var remaining = IsPaused ? pausedRemaining : deadlineUtc - utcNow;
            return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
        }

        public void Pause(DateTime utcNow)
        {
            if (Kind == SessionKind.None || IsPaused) return;
            pausedRemaining = Remaining(utcNow);
            IsPaused = true;
        }

        public void Resume(DateTime utcNow)
        {
            if (Kind == SessionKind.None || !IsPaused) return;
            deadlineUtc = utcNow.Add(pausedRemaining);
            IsPaused = false;
        }

        public void Stop() { Kind = SessionKind.None; IsPaused = false; }

        // A completed session becomes None before returning, so the event fires once only.
        public SessionKind Tick(DateTime utcNow, DateTime localNow)
        {
            EnsureDate(localNow);
            if (Kind == SessionKind.None || IsPaused || utcNow < deadlineUtc) return SessionKind.None;
            var completed = Kind;
            Stop();
            // Attribute a delayed wake-up completion to its deadline date, not the wake-up date.
            DateTime completionDate = localNow.Add(deadlineUtc - utcNow).Date;
            if (completed == SessionKind.Focus && completionDate == StatisticsDate)
            {
                CompletedRounds++;
                CompletedMinutes += focusMinutes;
            }
            return completed;
        }
    }
}
