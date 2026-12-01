using System.Collections.Generic;
using UnityEngine;

namespace RacingGame
{
    /// <summary>
    /// Tracks one car around the circuit: nearest centre-line sample, checkpoints, laps, lap times,
    /// race position progress, wrong-way and off-road detection.
    /// A lap only counts when all checkpoints were passed in order (no short-cuts or reversing over the line).
    /// </summary>
    public class RaceProgress
    {
        readonly TrackBuilder track;
        readonly CarController car;
        readonly int[] checkpoints;
        float wrongWayTimer;

        public int NearestIndex { get; private set; }
        public int RawLoops { get; private set; }           // +1 every forward line crossing, -1 backward
        public int LapsCompleted { get; private set; }
        public int NextCheckpoint { get; private set; }
        public bool Finished { get; private set; }
        public float FinishTime { get; private set; }
        public float LapStartTime { get; private set; }
        public float BestLap { get; private set; } = -1f;
        public float LastLap { get; private set; } = -1f;
        public bool WrongWay { get; private set; }
        public float DistanceFromCentre { get; private set; }
        public readonly List<float> LapTimes = new List<float>();

        public int CurrentLap => Mathf.Min(LapsCompleted + 1, RaceManager.TotalLaps);

        /// <summary>Continuous progress value used to rank cars (bigger = further ahead).</summary>
        public float TotalProgress
        {
            get
            {
                Vector3 offset = car.transform.position - track.Points[NearestIndex];
                float frac = Vector3.Dot(offset, track.Tangents[NearestIndex]) / TrackBuilder.SampleSpacing;
                return RawLoops * track.Count + NearestIndex + Mathf.Clamp(frac, -0.5f, 0.5f);
            }
        }

        public RaceProgress(TrackBuilder track, CarController car)
        {
            this.track = track;
            this.car = car;
            int n = track.Count;
            checkpoints = new[] { n / 4, n / 2, 3 * n / 4 };
        }

        public void Reset(int startIndex)
        {
            NearestIndex = startIndex;
            RawLoops = 0;
            LapsCompleted = 0;
            NextCheckpoint = 0;
            Finished = false;
            FinishTime = 0f;
            LapStartTime = 0f;
            BestLap = -1f;
            LastLap = -1f;
            LapTimes.Clear();
            ClearWrongWay();
        }

        public void StartTiming(float raceTime) { LapStartTime = raceTime; }

        public void ClearWrongWay() { wrongWayTimer = 0f; WrongWay = false; }

        /// <summary>Called after a respawn so the index jumps to the new location.</summary>
        public void Resync()
        {
            NearestIndex = track.FindNearest(car.transform.position);
            DistanceFromCentre = FlatDistance(track.Points[NearestIndex], car.transform.position);
            ClearWrongWay();
        }

        // ANI-13  Lap & checkpoint tracking (lap counting, lap timing, wrong-way and off-road detection)
        public void UpdateProgress(float raceTime, float dt)
        {
            int prev = NearestIndex;
            Vector3 pos = car.transform.position;
            int idx = track.FindNearest(pos, prev, 25);
            if (FlatDistance(track.Points[idx], pos) > 25f) idx = track.FindNearest(pos); // lost: full search

            int n = track.Count;
            if (prev > n * 3 / 4 && idx < n / 4)
            {
                RawLoops++;
                if (NextCheckpoint >= checkpoints.Length && !Finished) CompleteLap(raceTime);
            }
            else if (prev < n / 4 && idx > n * 3 / 4)
            {
                RawLoops--;
            }
            NearestIndex = idx;

            if (NextCheckpoint < checkpoints.Length)
            {
                int cp = checkpoints[NextCheckpoint];
                if (idx >= cp && idx < cp + 40) NextCheckpoint++;
            }

            DistanceFromCentre = FlatDistance(track.Points[idx], pos);
            car.OffRoad = DistanceFromCentre > track.HalfWidth + 1.4f;

            float dot = Vector3.Dot(car.transform.forward, track.Tangents[idx]);
            if (dot < -0.35f && car.Speed > 4f) wrongWayTimer += dt; else wrongWayTimer = 0f;
            WrongWay = wrongWayTimer > 1f;
        }

        void CompleteLap(float raceTime)
        {
            float lap = raceTime - LapStartTime;
            LapTimes.Add(lap);
            LastLap = lap;
            if (BestLap < 0f || lap < BestLap) BestLap = lap;
            LapStartTime = raceTime;
            LapsCompleted++;
            NextCheckpoint = 0;
            if (LapsCompleted >= RaceManager.TotalLaps)
            {
                Finished = true;
                FinishTime = raceTime;
            }
        }

        static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f; b.y = 0f;
            return Vector3.Distance(a, b);
        }
    }
}
