using UnityEngine;

namespace RacingGame
{
    /// <summary>
    /// Head-up display drawn with Unity's immediate-mode GUI (no UI package needed):
    /// lap / position / timers, leaderboard, speedometer, nitro bar, live minimap, countdown,
    /// weather indicator, wrong-way warning, help panel, pause menu and results screen.
    /// </summary>
    public class RaceHUD : MonoBehaviour
    {
        RaceManager race;
        Texture2D minimap;
        Rect mapWorld;            // world-space x/z rectangle shown by the minimap
        GUIStyle small, normal, big, huge, title;
        float scale;
        string playerName;
        bool focusedName;
        GUIStyle inputStyle;
        System.Collections.Generic.List<RaceResult> cachedTop;
        int cachedTotal;
        float nextLeaderboardRefresh;
        const float VirtualHeight = 1080f;

        public void Init(RaceManager manager)
        {
            race = manager;
            playerName = PlayerPrefs.GetString("CityLapRacer.LastName", "Player");
            CreateMinimap();
        }

        // OBJ-20  Minimap (track outline rendered into a texture once; car dots drawn live)
        void CreateMinimap()
        {
            var track = race.Track;
            Bounds b = track.Bounds;
            float pad = 20f;
            mapWorld = new Rect(b.min.x - pad, b.min.z - pad, b.size.x + 2f * pad, b.size.z + 2f * pad);
            int w = 320, h = Mathf.RoundToInt(w * mapWorld.height / mapWorld.width);
            minimap = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var clear = new Color[w * h];
            for (int i = 0; i < clear.Length; i++) clear[i] = new Color(0f, 0f, 0f, 0f);
            minimap.SetPixels(clear);

            // lake
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    Vector2 wp = MapToWorld(x, y, w, h);
                    float dx = (wp.x - EnvironmentBuilder.LakeCentre.x) / EnvironmentBuilder.LakeRadiusX;
                    float dz = (wp.y - EnvironmentBuilder.LakeCentre.z) / EnvironmentBuilder.LakeRadiusZ;
                    if (dx * dx + dz * dz < 1f) minimap.SetPixel(x, y, new Color(0.2f, 0.5f, 0.9f, 0.7f));
                }

            float pxPerM = w / mapWorld.width;
            int outer = Mathf.Max(3, Mathf.RoundToInt(track.HalfWidth * pxPerM) + 2);
            int inner = Mathf.Max(2, outer - 2);
            Stamp(track, outer, new Color(1f, 1f, 1f, 0.95f), w, h);
            Stamp(track, inner, new Color(0.15f, 0.15f, 0.17f, 0.95f), w, h);

            // start line
            for (int o = -outer; o <= outer; o++)
            {
                Vector3 p = track.Points[0] + track.Rights[0] * (o / pxPerM);
                Vector2 m = WorldToMap(p, w, h);
                minimap.SetPixel((int)m.x, (int)m.y, Color.red);
                minimap.SetPixel((int)m.x + 1, (int)m.y, Color.red);
            }
            minimap.Apply();
        }

        void Stamp(TrackBuilder track, int r, Color c, int w, int h)
        {
            for (int i = 0; i < track.Count; i++)
            {
                Vector2 m = WorldToMap(track.Points[i], w, h);
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (dx * dx + dy * dy > r * r) continue;
                        int x = (int)m.x + dx, y = (int)m.y + dy;
                        if (x >= 0 && y >= 0 && x < w && y < h) minimap.SetPixel(x, y, c);
                    }
            }
        }

        Vector2 WorldToMap(Vector3 p, int w, int h) =>
            new Vector2((p.x - mapWorld.xMin) / mapWorld.width * w, (p.z - mapWorld.yMin) / mapWorld.height * h);

        Vector2 MapToWorld(int x, int y, int w, int h) =>
            new Vector2(mapWorld.xMin + (x + 0.5f) / w * mapWorld.width, mapWorld.yMin + (y + 0.5f) / h * mapWorld.height);

        void BuildStyles()
        {
            if (small != null) return;
            small = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold };
            small.normal.textColor = Color.white;
            normal = new GUIStyle(small) { fontSize = 26 };
            big = new GUIStyle(small) { fontSize = 44, alignment = TextAnchor.MiddleCenter };
            huge = new GUIStyle(small) { fontSize = 150, alignment = TextAnchor.MiddleCenter };
            title = new GUIStyle(small) { fontSize = 60, alignment = TextAnchor.MiddleCenter };
        }

        // OBJ-21  HUD (all on-screen information)
        void OnGUI()
        {
            if (race == null || race.Player == null) return;
            BuildStyles();
            scale = Screen.height / VirtualHeight;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            float W = Screen.width / scale, H = VirtualHeight;

            var p = race.Player;
            var prog = p.Progress;

            if (race.State != RaceState.Intro)
            {
                DrawRacePanel(prog);
                DrawLeaderboard(W);
                DrawSpeedometer(W, H, p);
                DrawMinimap(W);
                DrawWeather(W);
            }
            else
            {
                Shadow(new Rect(0, 80, W, 80), "CITY LAP RACER", title);
                Shadow(new Rect(0, H - 140, W, 50), "Press SPACE to skip intro", normal, TextAnchor.MiddleCenter);
            }

            if (race.State == RaceState.Countdown)
            {
                int n = Mathf.CeilToInt(race.CountdownValue);
                if (n >= 1 && n <= 3) Shadow(new Rect(0, H * 0.3f, W, 200), n.ToString(), huge, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.2f));
            }
            if (race.GoMessageTimer > 0f) Shadow(new Rect(0, H * 0.3f, W, 200), "GO!", huge, TextAnchor.MiddleCenter, new Color(0.3f, 1f, 0.4f));
            if (race.FinalLapMessageTimer > 0f) Shadow(new Rect(0, H * 0.22f, W, 80), "FINAL LAP!", big, TextAnchor.MiddleCenter, new Color(1f, 0.6f, 0.2f));

            if (race.State == RaceState.Racing)
            {
                if (prog.WrongWay) Banner(new Rect(W * 0.5f - 220, H * 0.38f, 440, 70), "WRONG WAY!", new Color(0.8f, 0.05f, 0.05f, 0.85f));
                else if (p.OffRoad && p.SpeedKmh > 20f) Shadow(new Rect(0, H * 0.42f, W, 40), "OFF TRACK - get back on the road", small, TextAnchor.MiddleCenter, new Color(1f, 0.8f, 0.3f));
            }

            if (race.ShowHelp && race.State != RaceState.Intro) DrawHelp(H);
            if (race.State == RaceState.Finished && !race.ResultSaved) DrawResults(W, H);
            if (race.Paused) DrawPauseMenu(W, H);
            bool boardVisible = (race.State == RaceState.Finished && race.ResultSaved) || (race.ShowLeaderboard && !race.TextInputActive);
            if (boardVisible) AnimateLeaderboardToggle(W, H);
        }

        void DrawRacePanel(RaceProgress prog)
        {
            Box(new Rect(20, 20, 330, 200));
            Shadow(new Rect(40, 30, 300, 40), $"LAP  {prog.CurrentLap} / {RaceManager.TotalLaps}", normal);
            Shadow(new Rect(40, 66, 300, 40), $"POS  {race.PositionOf(race.Player)} / {race.Cars.Count}", normal);
            float lapTime = race.State == RaceState.Racing ? race.RaceTime - prog.LapStartTime : 0f;
            Shadow(new Rect(40, 110, 300, 30), $"Race time   {FormatTime(race.RaceTime)}", small);
            Shadow(new Rect(40, 136, 300, 30), $"Lap time     {FormatTime(lapTime)}", small);
            Shadow(new Rect(40, 162, 300, 30), $"Last lap     {(prog.LastLap > 0 ? FormatTime(prog.LastLap) : "--:--.--")}", small);
            Shadow(new Rect(40, 188, 300, 30), $"Best lap     {(prog.BestLap > 0 ? FormatTime(prog.BestLap) : "--:--.--")}", small, TextAnchor.UpperLeft, new Color(0.6f, 1f, 0.6f));
        }

        void DrawLeaderboard(float W)
        {
            int n = race.Standings.Count;
            Box(new Rect(20, 232, 330, 20 + n * 30));
            for (int i = 0; i < n; i++)
            {
                var c = race.Standings[i];
                var r = new Rect(40, 240 + i * 30, 300, 30);
                GUI.color = c.Paint;
                GUI.DrawTexture(new Rect(40, 248 + i * 30, 14, 14), Texture2D.whiteTexture);
                GUI.color = Color.white;
                string status = c.Progress.Finished ? FormatTime(c.Progress.FinishTime) : $"Lap {c.Progress.CurrentLap}";
                Shadow(new Rect(64, r.y, 160, 30), $"{i + 1}. {c.DisplayName}", small, TextAnchor.UpperLeft, c.IsPlayer ? new Color(1f, 0.9f, 0.3f) : Color.white);
                Shadow(new Rect(200, r.y, 130, 30), status, small, TextAnchor.UpperRight);
            }
        }

        void DrawSpeedometer(float W, float H, CarController p)
        {
            var area = new Rect(W - 330, H - 190, 310, 170);
            Box(area);
            Shadow(new Rect(area.x, area.y + 5, area.width - 90, 90), Mathf.RoundToInt(p.SpeedKmh).ToString(), new GUIStyle(big) { fontSize = 72, alignment = TextAnchor.MiddleRight });
            Shadow(new Rect(area.xMax - 85, area.y + 45, 80, 40), "km/h", normal);
            // speed bar
            float speed01 = Mathf.Clamp01(p.SpeedKmh / 220f);
            Bar(new Rect(area.x + 20, area.y + 100, area.width - 40, 14), speed01, Color.Lerp(new Color(0.3f, 0.9f, 0.3f), new Color(1f, 0.3f, 0.2f), speed01));
            // nitro bar
            Shadow(new Rect(area.x + 20, area.y + 120, 200, 30), p.NitroActive ? "NITRO  ACTIVE" : "NITRO  [Shift]", small, TextAnchor.UpperLeft, new Color(0.5f, 0.8f, 1f));
            Bar(new Rect(area.x + 20, area.y + 146, area.width - 40, 12), p.Nitro, new Color(0.3f, 0.65f, 1f));
        }

        // ANI-20  Minimap update (moves each car's dot along the track every frame)
        void DrawMinimap(float W)
        {
            float mw = 330f, mh = mw * minimap.height / minimap.width;
            var r = new Rect(W - mw - 20, 20, mw, mh);
            Box(new Rect(r.x - 6, r.y - 6, r.width + 12, r.height + 12));
            GUI.DrawTexture(r, minimap);
            foreach (var c in race.Cars)
            {
                Vector3 pos = c.transform.position;
                float x = r.x + (pos.x - mapWorld.xMin) / mapWorld.width * r.width;
                float y = r.yMax - (pos.z - mapWorld.yMin) / mapWorld.height * r.height;
                float s = c.IsPlayer ? 14f : 10f;
                if (c.IsPlayer)
                {
                    GUI.color = Color.white;
                    GUI.DrawTexture(new Rect(x - s * 0.5f - 2, y - s * 0.5f - 2, s + 4, s + 4), Texture2D.whiteTexture);
                }
                GUI.color = c.Paint;
                GUI.DrawTexture(new Rect(x - s * 0.5f, y - s * 0.5f, s, s), Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
        }

        void DrawWeather(float W)
        {
            var wx = race.Weather;
            string auto = wx.AutoCycle ? $"auto: next change in {Mathf.CeilToInt(wx.TimeToNextChange)}s" : "auto cycle OFF";
            Color c = wx.Current == WeatherType.Sunny ? new Color(1f, 0.85f, 0.3f) : wx.Current == WeatherType.Rain ? new Color(0.6f, 0.8f, 1f) : new Color(0.7f, 0.7f, 1f);
            Box(new Rect(W * 0.5f - 170, 20, 340, 70));
            Shadow(new Rect(W * 0.5f - 170, 24, 340, 36), "WEATHER: " + wx.WeatherName, normal, TextAnchor.UpperCenter, c);
            Shadow(new Rect(W * 0.5f - 170, 58, 340, 30), auto, small, TextAnchor.UpperCenter, new Color(0.85f, 0.85f, 0.85f));
        }

        void DrawHelp(float H)
        {
            string[] lines =
            {
                "W / Up      accelerate",
                "S / Down    brake / reverse",
                "A D / Arrows  steer",
                "Space       handbrake (drift)",
                "Shift       nitro boost",
                "C           change camera",
                "1 2 3       sunny / rain / night",
                "4           auto weather on/off",
                "T  respawn   R  restart",
                "L           leaderboard",
                "P / Esc  pause    H  hide help",
            };
            var area = new Rect(20, H - 30 - lines.Length * 26 - 20, 380, lines.Length * 26 + 30);
            Box(area);
            for (int i = 0; i < lines.Length; i++)
                Shadow(new Rect(area.x + 18, area.y + 12 + i * 26, 360, 26), lines[i], small);
        }

        void DrawResults(float W, float H)
        {
            var area = new Rect(W * 0.5f - 330, H * 0.5f - 250, 660, 500);
            Box(area, 0.85f);
            Shadow(new Rect(area.x, area.y + 15, area.width, 60), "RACE FINISHED", title, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.3f));
            Shadow(new Rect(area.x + 40, area.y + 95, 600, 30), "POS   DRIVER            TOTAL TIME      BEST LAP", small, TextAnchor.UpperLeft, new Color(0.8f, 0.8f, 0.8f));
            for (int i = 0; i < race.Standings.Count; i++)
            {
                var c = race.Standings[i];
                string total = c.Progress.Finished ? FormatTime(c.Progress.FinishTime) : $"racing (lap {c.Progress.CurrentLap})";
                string best = c.Progress.BestLap > 0 ? FormatTime(c.Progress.BestLap) : "--";
                var col = c.IsPlayer ? new Color(1f, 0.9f, 0.3f) : Color.white;
                float y = area.y + 135 + i * 40;
                Shadow(new Rect(area.x + 40, y, 60, 36), (i + 1).ToString(), normal, TextAnchor.UpperLeft, col);
                Shadow(new Rect(area.x + 110, y, 200, 36), c.DisplayName, normal, TextAnchor.UpperLeft, col);
                Shadow(new Rect(area.x + 300, y + 4, 200, 36), total, small, TextAnchor.UpperLeft, col);
                Shadow(new Rect(area.x + 500, y + 4, 140, 36), best, small, TextAnchor.UpperLeft, col);
            }

            // name entry -> saved into the SQLite leaderboard
            float ny = area.yMax - 140;
            Shadow(new Rect(area.x + 40, ny, 300, 30), "Enter your name for the leaderboard:", small);
            GUI.SetNextControlName("NameField");
            playerName = GUI.TextField(new Rect(area.x + 40, ny + 34, 360, 44), playerName ?? "", 16, InputStyle());
            if (!focusedName) { GUI.FocusControl("NameField"); focusedName = true; }
            bool enter = Event.current.type == EventType.KeyDown &&
                         (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter);
            if (GUI.Button(new Rect(area.x + 420, ny + 34, 200, 44), "Save score") || enter)
            {
                if (enter) Event.current.Use();
                race.SavePlayerResult(playerName);
                focusedName = false;
            }
            if (!LeaderboardDatabase.IsOpen)
                Shadow(new Rect(area.x + 40, ny + 84, 600, 30), "Database not available: " + LeaderboardDatabase.LastError, small, TextAnchor.UpperLeft, new Color(1f, 0.5f, 0.4f));
            if (GUI.Button(new Rect(area.x + 420, area.yMax - 50, 200, 36), "Skip / race again")) race.Restart();
        }

        // ANI-23  Leaderboard toggle (key L / pause menu): shows the panel and refreshes it from the database every second
        void AnimateLeaderboardToggle(float W, float H)
        {
            DrawLeaderboardPanel(W, H);
        }

        // OBJ-22  Leaderboard panel (top 10 fastest races read from the SQLite database)
        void DrawLeaderboardPanel(float W, float H)
        {
            if (Time.unscaledTime > nextLeaderboardRefresh || cachedTop == null)
            {
                cachedTop = LeaderboardDatabase.TopRaces(10);
                cachedTotal = LeaderboardDatabase.TotalRaces();
                nextLeaderboardRefresh = Time.unscaledTime + 1f;
            }
            var area = new Rect(W * 0.5f - 470, H * 0.5f - 300, 940, 600);
            Box(area, 0.9f);
            Shadow(new Rect(area.x, area.y + 12, area.width, 60), "LEADERBOARD", title, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.3f));
            if (race.ResultSaved && race.SavedRank > 0)
                Shadow(new Rect(area.x, area.y + 72, area.width, 30), $"Your time is rank #{race.SavedRank} of {cachedTotal} races", small, TextAnchor.UpperCenter, new Color(0.5f, 1f, 0.5f));

            var head = new Color(0.75f, 0.75f, 0.75f);
            float[] cx = { 30, 100, 330, 480, 630, 720, 830 };
            string[] heads = { "RANK", "NAME", "TOTAL", "BEST LAP", "POS", "WEATHER", "DATE" };
            for (int i = 0; i < heads.Length; i++) Shadow(new Rect(area.x + cx[i], area.y + 110, 200, 30), heads[i], small, TextAnchor.UpperLeft, head);

            if (cachedTop.Count == 0)
                Shadow(new Rect(area.x, area.y + 250, area.width, 40), "No races saved yet - finish 3 laps to set the first record!", normal, TextAnchor.UpperCenter);
            for (int i = 0; i < cachedTop.Count; i++)
            {
                var r = cachedTop[i];
                float y = area.y + 145 + i * 36;
                var col = i == 0 ? new Color(1f, 0.85f, 0.3f) : Color.white;
                Shadow(new Rect(area.x + cx[0], y, 70, 34), "#" + (i + 1), small, TextAnchor.UpperLeft, col);
                Shadow(new Rect(area.x + cx[1], y, 220, 34), r.PlayerName, small, TextAnchor.UpperLeft, col);
                Shadow(new Rect(area.x + cx[2], y, 140, 34), FormatTime(r.TotalTime), small, TextAnchor.UpperLeft, col);
                Shadow(new Rect(area.x + cx[3], y, 140, 34), FormatTime(r.BestLap), small, TextAnchor.UpperLeft, col);
                Shadow(new Rect(area.x + cx[4], y, 80, 34), $"{r.FinishPosition}/{r.Cars}", small, TextAnchor.UpperLeft, col);
                Shadow(new Rect(area.x + cx[5], y, 110, 34), r.Weather, small, TextAnchor.UpperLeft, col);
                Shadow(new Rect(area.x + cx[6], y, 120, 34), r.PlayedAt != null && r.PlayedAt.Length >= 10 ? r.PlayedAt.Substring(0, 10) : r.PlayedAt, small, TextAnchor.UpperLeft, col);
            }

            var foot = new GUIStyle(small) { fontSize = 14, fontStyle = FontStyle.Normal, wordWrap = true };
            Shadow(new Rect(area.x + 30, area.yMax - 90, area.width - 60, 40), "SQLite database: " + (LeaderboardDatabase.DatabasePath ?? "-"), foot, TextAnchor.UpperLeft, new Color(0.7f, 0.7f, 0.7f));
            if (race.State == RaceState.Finished)
            {
                if (GUI.Button(new Rect(area.x + 250, area.yMax - 55, 200, 42), "Race again (R)")) race.Restart();
                if (GUI.Button(new Rect(area.x + 490, area.yMax - 55, 200, 42), "Quit")) race.Quit();
            }
            else if (GUI.Button(new Rect(area.x + 370, area.yMax - 55, 200, 42), "Close (L)")) race.ShowLeaderboard = false;
        }

        GUIStyle InputStyle()
        {
            if (inputStyle == null)
            {
                inputStyle = new GUIStyle(GUI.skin.textField) { fontSize = 24, alignment = TextAnchor.MiddleLeft };
                inputStyle.padding = new RectOffset(10, 10, 4, 4);
            }
            return inputStyle;
        }

        void DrawPauseMenu(float W, float H)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture);
            GUI.color = Color.white;
            var area = new Rect(W * 0.5f - 170, H * 0.5f - 200, 340, 400);
            Box(area, 0.85f);
            Shadow(new Rect(area.x, area.y + 20, area.width, 60), "PAUSED", title, TextAnchor.MiddleCenter);
            if (GUI.Button(new Rect(area.x + 50, area.y + 110, 240, 50), "Resume (P)")) race.TogglePause();
            if (GUI.Button(new Rect(area.x + 50, area.y + 175, 240, 50), "Restart race (R)")) race.Restart();
            if (GUI.Button(new Rect(area.x + 50, area.y + 240, 240, 50), "Leaderboard (L)")) race.ShowLeaderboard = !race.ShowLeaderboard;
            if (GUI.Button(new Rect(area.x + 50, area.y + 305, 240, 50), "Quit")) race.Quit();
        }

        // ------------------------------------------------------------------ drawing helpers

        static void Box(Rect r, float alpha = 0.5f)
        {
            GUI.color = new Color(0f, 0f, 0f, alpha);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        static void Bar(Rect r, float value, Color c)
        {
            GUI.color = new Color(1f, 1f, 1f, 0.15f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = c;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(value), r.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        static void Banner(Rect r, string text, Color bg)
        {
            GUI.color = bg;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
            var st = new GUIStyle(GUI.skin.label) { fontSize = 44, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            st.normal.textColor = Color.white;
            GUI.Label(r, text, st);
        }

        static void Shadow(Rect r, string text, GUIStyle style, TextAnchor anchor = TextAnchor.UpperLeft, Color? color = null)
        {
            var st = new GUIStyle(style);
            st.alignment = anchor == TextAnchor.UpperLeft ? style.alignment : anchor;
            st.normal.textColor = new Color(0f, 0f, 0f, 0.8f);
            GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, st);
            st.normal.textColor = color ?? Color.white;
            GUI.Label(r, text, st);
        }

        static string FormatTime(float t)
        {
            if (t < 0f) t = 0f;
            int m = (int)(t / 60f);
            float s = t - m * 60f;
            return $"{m:00}:{s:00.00}";
        }
    }
}
