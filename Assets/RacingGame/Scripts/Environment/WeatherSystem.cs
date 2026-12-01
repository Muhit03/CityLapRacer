using System.Collections.Generic;
using UnityEngine;

namespace RacingGame
{
    public enum WeatherType { Sunny = 0, Rain = 1, Night = 2 }

    /// <summary>
    /// Dynamic weather and time of day. Blends smoothly between Sunny, Rain and Night:
    /// sun/moon light, sky colour, ambient light, fog, rain particles, lightning + thunder,
    /// wet road reflections, tyre grip, car headlights, street lights and glowing windows.
    /// </summary>
    public class WeatherSystem : MonoBehaviour
    {
        public bool AutoCycle = true;
        public float CycleInterval = 20f;
        public float TransitionSeconds = 3f;

        public WeatherType Current { get; private set; } = WeatherType.Sunny;
        public float RainAmount { get; private set; }
        public float NightAmount { get; private set; }
        public float TimeToNextChange => Mathf.Max(0f, CycleInterval - cycleTimer);

        Light sun;
        Camera cam;
        ParticleSystem rain;
        AudioSource rainAudio;
        Material roadMat;
        List<CarController> cars;
        List<Light> streetLights;

        float cycleTimer, lightningTimer = 4f, flash, thunderDelay = -1f, lightCullTimer;

        // preset colours
        static readonly Color SkyDay = new Color(0.47f, 0.70f, 0.96f), SkyRain = new Color(0.40f, 0.44f, 0.50f), SkyNight = new Color(0.02f, 0.03f, 0.08f);
        static readonly Color AmbDay = new Color(0.58f, 0.62f, 0.70f), AmbRain = new Color(0.36f, 0.39f, 0.44f), AmbNight = new Color(0.07f, 0.08f, 0.15f);
        static readonly Color SunDay = new Color(1f, 0.95f, 0.86f), SunRain = new Color(0.72f, 0.76f, 0.84f), Moon = new Color(0.55f, 0.65f, 1f);
        static readonly Quaternion SunRot = Quaternion.Euler(48f, -35f, 0f), MoonRot = Quaternion.Euler(28f, 150f, 0f);

        public void Init(Camera camera, Material road, List<CarController> carList, List<Light> lamps)
        {
            cam = camera;
            roadMat = road;
            cars = carList;
            streetLights = lamps;
            CreateSun();
            CreateSky();
            CreateRain();
            ApplyWeather();
        }

        public string WeatherName
        {
            get
            {
                switch (Current)
                {
                    case WeatherType.Rain: return "RAIN";
                    case WeatherType.Night: return "NIGHT";
                    default: return "SUNNY";
                }
            }
        }

        // OBJ-16  Sun / Moon (directional light with soft shadows)
        void CreateSun()
        {
            var go = new GameObject("Sun");
            go.transform.SetParent(transform, false);
            sun = go.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.8f;
            go.transform.rotation = SunRot;
            RenderSettings.sun = sun;
        }

        // OBJ-19  Sky (camera background colour, flat ambient light and distance fog)
        void CreateSky()
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
        }

        // OBJ-17  Rain (particle system of stretched rain streaks that follows the camera)
        void CreateRain()
        {
            var go = new GameObject("Rain");
            go.transform.SetParent(transform, false);
            go.layer = 2; // Ignore Raycast layer
            rain = go.AddComponent<ParticleSystem>();
            rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = rain.main;
            main.loop = true;
            main.duration = 5f;
            main.startLifetime = 1.1f;
            main.startSpeed = 0f;
            main.startSize = 0.045f;
            main.maxParticles = 8000;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new Color(0.78f, 0.82f, 0.92f, 0.45f);
            main.gravityModifier = 0f;

            var shape = rain.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(70f, 1f, 70f);

            var vel = rain.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-1.5f);
            vel.y = new ParticleSystem.MinMaxCurve(-30f);
            vel.z = new ParticleSystem.MinMaxCurve(0.5f);

            var emission = rain.emission;
            emission.rateOverTime = 0f;

            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.velocityScale = 0.05f;
            pr.lengthScale = 1f;
            pr.sharedMaterial = Mats.Unlit(Color.white);
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.receiveShadows = false;

            rain.Play();

            rainAudio = go.AddComponent<AudioSource>();
            rainAudio.clip = SoundFX.Rain;
            rainAudio.loop = true;
            rainAudio.volume = 0f;
            rainAudio.spatialBlend = 0f;
            rainAudio.Play();
        }

        /// <summary>Change weather (smooth transition). Used by auto cycle and keys 1/2/3.</summary>
        public void SetWeather(WeatherType type)
        {
            Current = type;
            cycleTimer = 0f;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            AnimateAutoWeatherCycle(dt);
            AnimateWeatherTransition(dt);
            AnimateLightning(dt);
            ApplyWeather();
            AnimateNightLights(dt);
        }

        void LateUpdate() { AnimateRainFall(); }

        // ANI-07  Automatic weather cycle (picks a new random weather every CycleInterval seconds)
        void AnimateAutoWeatherCycle(float dt)
        {
            if (!AutoCycle) return;
            cycleTimer += dt;
            if (cycleTimer < CycleInterval) return;
            var next = (WeatherType)Random.Range(0, 3);
            if (next == Current) next = (WeatherType)(((int)next + 1) % 3);
            SetWeather(next);
        }

        // ANI-06  Weather transition (smoothly blends rain and night amounts toward the target weather)
        void AnimateWeatherTransition(float dt)
        {
            float targetRain = Current == WeatherType.Rain ? 1f : 0f;
            float targetNight = Current == WeatherType.Night ? 1f : 0f;
            float step = dt / TransitionSeconds;
            RainAmount = Mathf.MoveTowards(RainAmount, targetRain, step);
            NightAmount = Mathf.MoveTowards(NightAmount, targetNight, step);
        }

        // ANI-09  Lightning flash + delayed thunder during rain
        void AnimateLightning(float dt)
        {
            if (RainAmount > 0.8f)
            {
                lightningTimer -= dt;
                if (lightningTimer <= 0f)
                {
                    flash = 1f;
                    lightningTimer = Random.Range(6f, 13f);
                    thunderDelay = Random.Range(0.4f, 1.6f);
                }
            }
            if (thunderDelay > 0f)
            {
                thunderDelay -= dt;
                if (thunderDelay <= 0f) SoundFX.Play2D(SoundFX.Thunder, 0.8f);
            }
            // flickering decay
            flash = Mathf.Max(0f, flash - dt * (3f + Random.value * 6f));
        }

        void ApplyWeather()
        {
            float r = RainAmount, n = NightAmount;
            float f = flash * flash;

            Color sky = Color.Lerp(Color.Lerp(SkyDay, SkyRain, r), SkyNight, n);
            Color amb = Color.Lerp(Color.Lerp(AmbDay, AmbRain, r), AmbNight, n);
            sky = Color.Lerp(sky, new Color(0.85f, 0.88f, 1f), f * 0.7f);
            amb = Color.Lerp(amb, new Color(0.8f, 0.82f, 0.95f), f * 0.8f);

            cam.backgroundColor = sky;
            RenderSettings.ambientLight = amb;
            var sh = new UnityEngine.Rendering.SphericalHarmonicsL2();
            sh.AddAmbientLight(amb);
            RenderSettings.ambientProbe = sh;
            RenderSettings.reflectionIntensity = Mathf.Lerp(Mathf.Lerp(1f, 0.6f, r), 0.15f, n);

            RenderSettings.fogColor = Color.Lerp(sky, amb, 0.3f);
            RenderSettings.fogDensity = Mathf.Lerp(Mathf.Lerp(0.0013f, 0.0075f, r), 0.0045f, n);

            sun.color = Color.Lerp(Color.Lerp(SunDay, SunRain, r), Moon, n);
            sun.intensity = Mathf.Lerp(Mathf.Lerp(1.25f, 0.45f, r), 0.15f, n) + f * 2.5f;
            sun.transform.rotation = Quaternion.Slerp(SunRot, MoonRot, n);
            sun.shadowStrength = Mathf.Lerp(0.85f, 0.35f, Mathf.Max(r, n));

            // wet road: shinier and darker
            if (roadMat != null)
            {
                Mats.SetSmoothness(roadMat, Mathf.Lerp(0.15f, 0.82f, r));
                roadMat.color = Color.Lerp(Color.white, new Color(0.7f, 0.72f, 0.75f), r);
            }

            var emission = rain.emission;
            emission.rateOverTime = r * 3800f;
            rainAudio.volume = r * 0.45f;

            float grip = Mathf.Lerp(1f, 0.6f, r);
            foreach (var c in cars) c.GripMultiplier = grip;
        }

        // ANI-08  Rain fall (keeps the rain emitter above and ahead of the camera)
        void AnimateRainFall()
        {
            if (rain == null || cam == null) return;
            Vector3 fwd = cam.transform.forward; fwd.y = 0f;
            rain.transform.position = cam.transform.position + Vector3.up * 16f + fwd.normalized * 12f;
        }

        // ANI-10  Night lights (car headlights, street lights with distance culling, glowing windows)
        void AnimateNightLights(float dt)
        {
            bool carLights = NightAmount > 0.45f || RainAmount > 0.6f;
            foreach (var c in cars) c.SetLights(carLights);

            Mats.ApplyNightGlow(Mathf.SmoothStep(0f, 1f, NightAmount));

            lightCullTimer -= dt;
            if (lightCullTimer > 0f) return;
            lightCullTimer = 0.25f;
            // only light lamps near the camera (performance): real-time point lights are expensive
            Vector3 cp = cam.transform.position;
            float intensity = NightAmount * 2.4f;
            foreach (var l in streetLights)
            {
                bool near = (l.transform.position - cp).sqrMagnitude < 150f * 150f;
                l.enabled = intensity > 0.05f && near;
                l.intensity = intensity;
            }
        }
    }
}
