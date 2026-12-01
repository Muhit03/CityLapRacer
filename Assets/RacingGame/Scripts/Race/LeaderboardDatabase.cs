using System;
using System.Collections.Generic;
using System.IO;
using SQLite;
using UnityEngine;

namespace RacingGame
{
    /// <summary>One row of the race_results table.</summary>
    [Table("race_results")]
    public class RaceResult
    {
        [PrimaryKey, AutoIncrement] public int Id { get; set; }
        [Indexed] public string PlayerName { get; set; }
        public float TotalTime { get; set; }      // seconds for all 3 laps
        public float BestLap { get; set; }        // seconds
        public float Lap1 { get; set; }
        public float Lap2 { get; set; }
        public float Lap3 { get; set; }
        public int FinishPosition { get; set; }   // 1st, 2nd ... against the opponent cars
        public int Cars { get; set; }             // number of cars in the race
        public string Weather { get; set; }       // weather when the player finished
        public string PlayedAt { get; set; }      // "yyyy-MM-dd HH:mm"
    }

    /// <summary>
    /// Local SQLite database that stores every finished race and returns the leaderboard.
    /// In the Unity editor the file is saved in the project folder:  Database/CityLapRacer.db
    /// (open it with "DB Browser for SQLite" to see the table). In a built game it is in Application.persistentDataPath.
    /// </summary>
    public static class LeaderboardDatabase
    {
        static SQLiteConnection db;

        public static string DatabasePath { get; private set; }
        public static string LastError { get; private set; }
        public static bool IsOpen => db != null;

        static string ResolvePath()
        {
#if UNITY_EDITOR
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Database"));
#else
            string folder = Application.persistentDataPath;
#endif
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, "CityLapRacer.db");
        }

        /// <summary>Opens (or creates) the database file and the race_results table.</summary>
        public static bool Open()
        {
            if (db != null) return true;
            try
            {
                DatabasePath = ResolvePath();
                db = new SQLiteConnection(DatabasePath);
                db.CreateTable<RaceResult>();   // CREATE TABLE IF NOT EXISTS race_results (...)
                LastError = null;
                Debug.Log("[City Lap Racer] Leaderboard database: " + DatabasePath);
                return true;
            }
            catch (Exception e)
            {
                LastError = e.Message;
                Debug.LogError("[City Lap Racer] Could not open database: " + e);
                db = null;
                return false;
            }
        }

        public static void Close()
        {
            if (db == null) return;
            db.Close();
            db = null;
        }

        /// <summary>INSERT a finished race. Returns the new row id, or -1 on failure.</summary>
        public static int SaveResult(RaceResult r)
        {
            if (!Open()) return -1;
            try
            {
                db.Insert(r);
                return r.Id;
            }
            catch (Exception e)
            {
                LastError = e.Message;
                Debug.LogError("[City Lap Racer] Could not save result: " + e);
                return -1;
            }
        }

        /// <summary>Fastest races first (the leaderboard).</summary>
        public static List<RaceResult> TopRaces(int limit)
        {
            if (!Open()) return new List<RaceResult>();
            return db.Query<RaceResult>("SELECT * FROM race_results ORDER BY TotalTime ASC LIMIT ?", limit);
        }

        /// <summary>Leaderboard rank a total time would have (1 = fastest ever).</summary>
        public static int RankOf(float totalTime)
        {
            if (!Open()) return 0;
            return db.ExecuteScalar<int>("SELECT COUNT(*) FROM race_results WHERE TotalTime < ?", totalTime) + 1;
        }

        public static int TotalRaces()
        {
            if (!Open()) return 0;
            return db.ExecuteScalar<int>("SELECT COUNT(*) FROM race_results");
        }

        /// <summary>Best single lap ever recorded (seconds), or -1 if the table is empty.</summary>
        public static float RecordLap()
        {
            if (!Open() || TotalRaces() == 0) return -1f;
            return db.ExecuteScalar<float>("SELECT MIN(BestLap) FROM race_results");
        }
    }
}
