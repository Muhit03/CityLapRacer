using System.Collections.Generic;
using UnityEngine;

namespace RacingGame
{
    public enum RaceState { Intro, Countdown, Racing, Finished }

    /// <summary>
    /// Entry point of the game. Builds the whole world in code, spawns the player and opponent cars,
    /// and runs the race: intro -> countdown -> 3 laps -> results. Also handles pause / restart / respawn.
    /// Add this component to an empty GameObject (the editor menu "Racing Game" does it for you) and press Play.
    /// </summary>
    public class RaceManager : MonoBehaviour
    {
        public const int TotalLaps = 3;
        public static RaceManager Instance { get; private set; }

        [Header("Race settings")]
        [Range(0, 3)] public int opponentCount = 3;
        public float introSeconds = 4f;
        public bool autoWeatherCycle = true;
        [Tooltip("Seconds between automatic weather changes (max 20).")]
        public float weatherCycleSeconds = 20f;

        public RaceState State { get; private set; }
        public float RaceTime { get; private set; }
        public float CountdownValue { get; private set; }
        public float GoMessageTimer { get; private set; }
        public bool Paused { get; private set; }
        public bool ShowHelp { get; set; } = true;
        public float FinalLapMessageTimer { get; private set; }

        // leaderboard (SQLite)
        public bool ShowLeaderboard { get; set; }
        public bool ResultSaved { get; private set; }
        public int SavedRank { get; private set; }
        public int PlayerFinishPosition { get; private set; }
        public string FinishWeather { get; private set; }
        /// <summary>True while the player types a name, so letter keys do not trigger game shortcuts.</summary>
        public bool TextInputActive => State == RaceState.Finished && !ResultSaved;

        public TrackBuilder Track { get; private set; }
        public WeatherSystem Weather { get; private set; }
        public CameraRig CameraRig { get; private set; }
        public CarController Player { get; private set; }
        public readonly List<CarController> Cars = new List<CarController>();
        public readonly List<CarController> Standings = new List<CarController>();

        static readonly string[] Names = { "YOU", "Blaze", "Viper", "Storm" };
        static readonly Color[] Paints =
        {
            new Color(0.85f, 0.08f, 0.08f), new Color(0.10f, 0.35f, 0.90f),
            new Color(0.95f, 0.72f, 0.08f), new Color(0.10f, 0.68f, 0.30f),
        };

        float stateTimer;
        int lastBeep;
        int playerLapShown;

        void Awake()
        {
            Instance = this;
            Time.timeScale = 1f;
            Mats.ClearRegistry();
            QualitySettings.pixelLightCount = 8;
            QualitySettings.shadowDistance = 160f;
            BuildGame();
        }

        void OnDestroy()
        {
            LeaderboardDatabase.Close();
            if (Instance == this) Instance = null;
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }

        // ------------------------------------------------------------------ setup

        void BuildGame()
        {
            SoundFX.Init(gameObject);
            LeaderboardDatabase.Open();

            // world
            Track = new TrackBuilder();
            Track.Build(transform);
            var env = new EnvironmentBuilder(Track);
            env.Build(transform);

            // cars: opponents first on the grid, player starts at the back (must overtake!)
            var carsRoot = new GameObject("Cars").transform;
            carsRoot.SetParent(transform, false);
            Player = CarBuilder.CreateCar(Names[0], Paints[0], true, carsRoot);
            Player.Driver = new PlayerDriver();
            for (int i = 0; i < opponentCount; i++)
            {
                var rival = CarBuilder.CreateCar(Names[i + 1], Paints[i + 1], false, carsRoot);
                float lane = (i - 1) * 3.2f;
                float skill = 0.98f - i * 0.03f;           // 0.98, 0.95, 0.92 of top speed
                rival.TopSpeedScale = skill + 0.06f;
                rival.Driver = new OpponentDriver(Track, lane, skill, i * 1.7f);
                Cars.Add(rival);
            }
            Cars.Add(Player);
            foreach (var c in Cars)
            {
                c.Progress = new RaceProgress(Track, c);
                AddEngineSound(c);
            }
            Standings.AddRange(Cars);

            // camera
            Camera cam = SetupCamera();
            CameraRig = cam.gameObject.AddComponent<CameraRig>();
            CameraRig.Init(cam, Player);

            // weather
            DisableSceneDirectionalLights();
            Weather = gameObject.AddComponent<WeatherSystem>();
            Weather.AutoCycle = autoWeatherCycle;
            Weather.CycleInterval = Mathf.Clamp(weatherCycleSeconds, 5f, 20f);
            Weather.Init(cam, Track.RoadMaterial, Cars, env.StreetLights);

            // HUD + minimap
            gameObject.AddComponent<RaceHUD>().Init(this);

            ResetRace(true);
        }

        Camera SetupCamera()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = go.AddComponent<Camera>();
            }
            if (cam.GetComponent<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
            return cam;
        }

        static void DisableSceneDirectionalLights()
        {
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) l.enabled = false;
        }

        void AddEngineSound(CarController car)
        {
            var src = car.gameObject.AddComponent<AudioSource>();
            src.clip = SoundFX.Engine;
            src.loop = true;
            src.spatialBlend = car.IsPlayer ? 0f : 1f;
            src.minDistance = 6f;
            src.maxDistance = 90f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.dopplerLevel = car.IsPlayer ? 0f : 0.6f;
            src.Play();
            car.EngineAudio = src;
        }

        /// <summary>Puts all cars on the starting grid and starts the intro (first time) or countdown.</summary>
        void ResetRace(bool withIntro)
        {
            Paused = false;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            RaceTime = 0f;
            playerLapShown = 1;
            FinalLapMessageTimer = 0f;
            ResultSaved = false;
            SavedRank = 0;
            ShowLeaderboard = false;

            int slot = 0;
            foreach (var c in Cars)
            {
                if (c == Player) continue;
                PlaceOnGrid(c, slot++);
            }
            PlaceOnGrid(Player, slot);
            Player.Driver = new PlayerDriver();
            foreach (var c in Cars) c.ControlsEnabled = false;
            CameraRig.SetTarget(Player);

            if (withIntro)
            {
                State = RaceState.Intro;
                stateTimer = introSeconds;
                CameraRig.StartIntro(introSeconds);
            }
            else StartCountdown();
        }

        void PlaceOnGrid(CarController car, int slot)
        {
            int row = slot / 2, col = slot % 2;
            int idx = Track.Wrap(-3 - row * 4 - col * 2);
            float lateral = col == 0 ? -3.2f : 3.2f;
            Vector3 pos = Track.Points[idx] + Track.Rights[idx] * lateral;
            car.ResetTo(pos, Quaternion.LookRotation(Track.Tangents[idx]));
            car.Progress.Reset(idx);
        }

        void StartCountdown()
        {
            CameraRig.EndIntro();
            State = RaceState.Countdown;
            stateTimer = 3.99f;
            lastBeep = 4;
        }

        void StartRace()
        {
            State = RaceState.Racing;
            RaceTime = 0f;
            GoMessageTimer = 1.3f;
            SoundFX.Play2D(SoundFX.BeepGo, 0.7f);
            foreach (var c in Cars)
            {
                c.ControlsEnabled = true;
                c.Progress.StartTiming(0f);
            }
        }

        // ------------------------------------------------------------------ main loop

        void Update()
        {
            HandleKeyboardControls();
            if (Paused) return;
            float dt = Time.deltaTime;
            GoMessageTimer = Mathf.Max(0f, GoMessageTimer - dt);
            FinalLapMessageTimer = Mathf.Max(0f, FinalLapMessageTimer - dt);

            switch (State)
            {
                case RaceState.Intro:
                    stateTimer -= dt;
                    if (stateTimer <= 0f || GameInput.SkipPressed) StartCountdown();
                    break;
                case RaceState.Countdown:
                    AnimateCountdown(dt);
                    break;
                case RaceState.Racing:
                case RaceState.Finished:
                    RaceTime += dt;
                    foreach (var c in Cars) c.Progress.UpdateProgress(RaceTime, dt);
                    UpdateStandings();
                    CheckPlayerLaps();
                    break;
            }
        }

        // ANI-12  Countdown animation (3-2-1-GO with beeps), then releases the cars
        void AnimateCountdown(float dt)
        {
            stateTimer -= dt;
            CountdownValue = stateTimer;
            int n = Mathf.CeilToInt(stateTimer);
            if (n < lastBeep && n >= 1 && n <= 3)
            {
                lastBeep = n;
                SoundFX.Play2D(SoundFX.Beep, 0.6f);
            }
            if (stateTimer <= 0f) StartRace();
        }

        void CheckPlayerLaps()
        {
            var p = Player.Progress;
            if (State == RaceState.Racing && p.CurrentLap != playerLapShown)
            {
                playerLapShown = p.CurrentLap;
                if (playerLapShown == TotalLaps) FinalLapMessageTimer = 2.5f;
            }
            if (State == RaceState.Racing && p.Finished)
            {
                State = RaceState.Finished;
                PlayerFinishPosition = PositionOf(Player);
                FinishWeather = Weather.WeatherName;
                // the car keeps driving on autopilot after the finish line
                Player.Driver = new OpponentDriver(Track, 0f, 0.6f, 0f);
                SoundFX.Play2D(SoundFX.BeepGo, 0.7f);
            }
        }

        void UpdateStandings()
        {
            Standings.Sort((a, b) =>
            {
                bool fa = a.Progress.Finished, fb = b.Progress.Finished;
                if (fa && fb) return a.Progress.FinishTime.CompareTo(b.Progress.FinishTime);
                if (fa) return -1;
                if (fb) return 1;
                return b.Progress.TotalProgress.CompareTo(a.Progress.TotalProgress);
            });
        }

        public int PositionOf(CarController car) => Standings.IndexOf(car) + 1;

        // ANI-16  Keyboard interaction (pause, restart, respawn, camera, weather keys, help)
        void HandleKeyboardControls()
        {
            if (TextInputActive) return;   // typing a name on the results screen
            if (GameInput.PausePressed && State != RaceState.Intro) TogglePause();
            if (GameInput.RestartPressed) { Restart(); return; }
            if (Paused) return;
            if (GameInput.RespawnPressed && State == RaceState.Racing) RespawnCar(Player);
            if (GameInput.CameraPressed && State != RaceState.Intro) CameraRig.SwitchCameraView();
            if (GameInput.HelpPressed) ShowHelp = !ShowHelp;
            if (GameInput.LeaderboardPressed) ShowLeaderboard = !ShowLeaderboard;

            int w = GameInput.WeatherKey;
            if (w >= 1 && w <= 3) Weather.SetWeather((WeatherType)(w - 1));
            else if (w == 4) Weather.AutoCycle = !Weather.AutoCycle;
        }

        public void TogglePause()
        {
            Paused = !Paused;
            Time.timeScale = Paused ? 0f : 1f;
            AudioListener.pause = Paused;
        }

        public void Restart() => ResetRace(false);

        /// <summary>Stores the player's finished race in the SQLite leaderboard.</summary>
        public void SavePlayerResult(string playerName)
        {
            if (ResultSaved || !Player.Progress.Finished) return;
            var p = Player.Progress;
            if (string.IsNullOrWhiteSpace(playerName)) playerName = "Player";
            var row = new RaceResult
            {
                PlayerName = playerName.Trim(),
                TotalTime = p.FinishTime,
                BestLap = p.BestLap,
                Lap1 = p.LapTimes.Count > 0 ? p.LapTimes[0] : 0f,
                Lap2 = p.LapTimes.Count > 1 ? p.LapTimes[1] : 0f,
                Lap3 = p.LapTimes.Count > 2 ? p.LapTimes[2] : 0f,
                FinishPosition = PlayerFinishPosition,
                Cars = Cars.Count,
                Weather = FinishWeather,
                PlayedAt = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
            };
            SavedRank = LeaderboardDatabase.RankOf(row.TotalTime);
            if (LeaderboardDatabase.SaveResult(row) < 0) SavedRank = 0;
            PlayerPrefs.SetString("CityLapRacer.LastName", row.PlayerName);
            ResultSaved = true;
            ShowLeaderboard = true;
        }

        public void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ANI-17  Respawn car (puts a crashed / stuck car back on the track centre, facing forward)
        public void RespawnCar(CarController car)
        {
            int idx = car.Progress.NearestIndex;
            float lateral = Mathf.Clamp(Vector3.Dot(car.transform.position - Track.Points[idx], Track.Rights[idx]), -3.5f, 3.5f);
            Vector3 pos = Track.Points[idx] + Track.Rights[idx] * lateral;
            float nitro = car.Nitro;
            car.ResetTo(pos, Quaternion.LookRotation(Track.Tangents[idx]));
            car.Nitro = nitro;
            car.Progress.Resync();
        }

        // ------------------------------------------------------------------ auto bootstrap

        /// <summary>
        /// If you press Play in a scene that has no RaceManager, one is created automatically,
        /// so the game always starts even in Unity's default SampleScene.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoBootstrap()
        {
            if (FindFirstObjectByType<RaceManager>() != null) return;
            new GameObject("RaceManager (auto)").AddComponent<RaceManager>();
        }
    }
}
