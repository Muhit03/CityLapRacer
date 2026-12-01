using UnityEngine;

namespace RacingGame
{
    /// <summary>
    /// Arcade car physics on a Rigidbody: acceleration, braking, reverse, steering, tyre grip
    /// (reduced in rain / on grass / with handbrake for drifting) and nitro boost.
    /// Also animates wheels, brake lights, headlights, nitro flames and engine sound.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class CarController : MonoBehaviour
    {
        [Header("Performance")]
        public float MaxSpeed = 46f;          // m/s (~165 km/h)
        public float Acceleration = 13f;      // m/s^2
        public float BrakeForce = 30f;        // m/s^2
        public float ReverseSpeed = 10f;      // m/s
        public float TopSpeedScale = 1f;      // opponent skill scaling

        [Header("State")]
        public string DisplayName;
        public Color Paint;
        public bool IsPlayer;
        public bool ControlsEnabled;
        public float GripMultiplier = 1f;     // set by WeatherSystem (rain = slippery)
        public bool OffRoad;                  // set by RaceProgress
        [Range(0f, 1f)] public float Nitro = 1f;

        public CarDriver Driver;
        public RaceProgress Progress;
        public AudioSource EngineAudio;

        public float Speed { get; private set; }              // forward speed, m/s (negative = reversing)
        public float SpeedKmh => Mathf.Abs(Speed) * 3.6f;
        public bool NitroActive { get; private set; }
        public bool IsBraking { get; private set; }
        public bool LightsOn { get; private set; }

        Rigidbody rb;
        Transform body;
        Transform[] pivots, spinners;
        Light[] beams;
        Material headMat, brakeMat;
        GameObject[] flames;
        float wheelSpin, steerVisual, bodyRoll;

        public void Setup(string displayName, Color paint, bool isPlayer, Transform bodyT, Transform[] wheelPivots,
                          Transform[] wheelSpinners, Light[] headBeams, Material head, Material brake, GameObject[] nitroFlames)
        {
            DisplayName = displayName;
            Paint = paint;
            IsPlayer = isPlayer;
            body = bodyT;
            pivots = wheelPivots;
            spinners = wheelSpinners;
            beams = headBeams;
            headMat = head;
            brakeMat = brake;
            flames = nitroFlames;
            rb = GetComponent<Rigidbody>();
            foreach (var f in flames) f.SetActive(false);
        }

        /// <summary>Teleports the car (grid start, respawn) and clears its motion.</summary>
        public void ResetTo(Vector3 pos, Quaternion rot)
        {
            rb.position = pos;
            rb.rotation = rot;
            transform.SetPositionAndRotation(pos, rot);
            Compat.SetVelocity(rb, Vector3.zero);
            rb.angularVelocity = Vector3.zero;
            Speed = 0f;
            Nitro = 1f;
            NitroActive = false;
        }

        void Update()
        {
            if (Driver != null) Driver.Tick(this, Time.deltaTime);
            float dt = Time.deltaTime;
            AnimateWheels(dt);
            AnimateBrakeLights();
            AnimateEngineSound();
        }

        void FixedUpdate()
        {
            AnimateCarMovement(Time.fixedDeltaTime);
        }

        // ANI-01  Car movement (acceleration, braking, steering, grip, drifting) driven by keyboard / opponent input
        void AnimateCarMovement(float dt)
        {
            float throttle = 0f, steer = 0f;
            bool handbrake = false, nitroHeld = false;
            if (ControlsEnabled && Driver != null)
            {
                throttle = Driver.Throttle;
                steer = Driver.Steer;
                handbrake = Driver.Handbrake;
                nitroHeld = Driver.NitroHeld;
            }
            else handbrake = true; // hold the car on the grid before the start

            Vector3 v = Compat.GetVelocity(rb);
            float speedNow = Vector3.Dot(v, transform.forward);

            // --- steering: rotate the body; faster = gentler turn rate; no turning when stopped
            float absS = Mathf.Abs(speedNow);
            float steerRate = Mathf.Lerp(95f, 50f, absS / MaxSpeed) * (handbrake ? 1.35f : 1f);
            float yaw = steer * steerRate * Mathf.Clamp01(absS / 6f) * Mathf.Sign(speedNow) * dt;
            Quaternion rot = rb.rotation * Quaternion.Euler(0f, yaw, 0f);
            rb.MoveRotation(rot);
            Vector3 fwd = rot * Vector3.forward, right = rot * Vector3.right;

            // velocity split relative to the NEW heading -> turning creates sideways slip
            float fwdSpeed = Vector3.Dot(v, fwd);
            float latSpeed = Vector3.Dot(v, right);

            AnimateNitroBoost(nitroHeld && throttle > 0.1f, dt);

            float top = MaxSpeed * TopSpeedScale * (NitroActive ? 1.3f : 1f) * (OffRoad ? 0.5f : 1f);
            float accel = Acceleration * (NitroActive ? 1.7f : 1f);
            IsBraking = false;

            if (throttle > 0.05f)
            {
                if (fwdSpeed < -0.5f) { fwdSpeed = Mathf.MoveTowards(fwdSpeed, 0f, BrakeForce * dt); IsBraking = true; }
                else if (fwdSpeed < top)
                {
                    float t = Mathf.Clamp01(fwdSpeed / top);
                    fwdSpeed += accel * throttle * (1f - 0.6f * t * t) * dt;   // acceleration fades near top speed
                }
            }
            else if (throttle < -0.05f)
            {
                if (fwdSpeed > 0.5f) { fwdSpeed = Mathf.MoveTowards(fwdSpeed, 0f, BrakeForce * -throttle * dt); IsBraking = true; }
                else fwdSpeed = Mathf.Max(fwdSpeed - Acceleration * 0.6f * -throttle * dt, -ReverseSpeed);
            }
            else fwdSpeed = Mathf.MoveTowards(fwdSpeed, 0f, 2.5f * dt);        // rolling resistance

            if (fwdSpeed > top) fwdSpeed = Mathf.MoveTowards(fwdSpeed, top, (OffRoad ? 22f : 8f) * dt);
            if (handbrake) { fwdSpeed = Mathf.MoveTowards(fwdSpeed, 0f, BrakeForce * 0.55f * dt); IsBraking = true; }

            // --- tyre grip removes sideways slip (exponential decay). Less grip = longer slides.
            float grip = 7f * GripMultiplier * (handbrake ? 0.3f : 1f) * (OffRoad ? 0.8f : 1f);
            latSpeed = Mathf.Lerp(latSpeed, 0f, 1f - Mathf.Exp(-grip * dt));

            Compat.SetVelocity(rb, fwd * fwdSpeed + right * latSpeed);
            rb.angularVelocity = Vector3.zero;
            Speed = fwdSpeed;
        }

        // ANI-11  Nitro boost (drains while held, recharges slowly, shows exhaust flames)
        void AnimateNitroBoost(bool wantsBoost, float dt)
        {
            if (wantsBoost && Nitro > 0.02f)
            {
                NitroActive = true;
                Nitro = Mathf.Max(0f, Nitro - dt * 0.33f);
            }
            else
            {
                NitroActive = false;
                Nitro = Mathf.Min(1f, Nitro + dt * 0.07f);
            }
        }

        // ANI-02  Wheel animation (rolling spin from speed, front-wheel steering, body roll)
        void AnimateWheels(float dt)
        {
            if (spinners == null) return;
            const float radius = 0.38f;
            wheelSpin = (wheelSpin + Speed * dt / radius * Mathf.Rad2Deg) % 360f;
            float steerInput = Driver != null && ControlsEnabled ? Driver.Steer : 0f;
            steerVisual = Mathf.Lerp(steerVisual, steerInput * 28f, 1f - Mathf.Exp(-10f * dt));

            for (int i = 0; i < 4; i++) spinners[i].localRotation = Quaternion.Euler(wheelSpin, 0f, 0f);
            pivots[0].localRotation = Quaternion.Euler(0f, steerVisual, 0f);
            pivots[1].localRotation = Quaternion.Euler(0f, steerVisual, 0f);

            float targetRoll = -steerInput * Mathf.Clamp01(Mathf.Abs(Speed) / MaxSpeed) * 3.5f;
            bodyRoll = Mathf.Lerp(bodyRoll, targetRoll, 1f - Mathf.Exp(-5f * dt));
            float pitch = IsBraking ? 1.2f : (NitroActive ? -1.2f : 0f);
            body.localRotation = Quaternion.Euler(pitch, 0f, bodyRoll);

            for (int i = 0; i < flames.Length; i++)
            {
                flames[i].SetActive(NitroActive);
                if (NitroActive) flames[i].transform.localScale = new Vector3(0.18f, 0.18f, Random.Range(0.5f, 1.1f));
            }
        }

        // ANI-14  Brake lights (glow bright red while braking, dim red when headlights are on)
        void AnimateBrakeLights()
        {
            Color c = IsBraking ? new Color(3f, 0.1f, 0.05f) : (LightsOn ? new Color(0.8f, 0.03f, 0.02f) : Color.black);
            Mats.SetEmission(brakeMat, c);
        }

        // ANI-21  Headlights on/off — called by the WeatherSystem at night and in heavy rain
        public void SetLights(bool on)
        {
            if (LightsOn == on) return;
            LightsOn = on;
            foreach (var b in beams) b.enabled = on;
            Mats.SetEmission(headMat, on ? new Color(2.5f, 2.4f, 2f) : Color.black);
        }

        // ANI-18  Engine sound (pitch follows speed, extra pitch on nitro)
        void AnimateEngineSound()
        {
            if (EngineAudio == null) return;
            float t = Mathf.Abs(Speed) / (MaxSpeed * 1.3f);
            EngineAudio.pitch = Mathf.Lerp(0.55f, 2.1f, t) + (NitroActive ? 0.15f : 0f);
            EngineAudio.volume = (IsPlayer ? 0.22f : 0.5f) * (0.6f + 0.4f * t);
        }

        void OnCollisionEnter(Collision c)
        {
            float impact = c.relativeVelocity.magnitude;
            if (impact < 5f) return;
            if (IsPlayer)
            {
                SoundFX.Play2D(SoundFX.Crash, Mathf.Clamp01(impact / 25f));
                if (RaceManager.Instance != null && RaceManager.Instance.CameraRig != null)
                    RaceManager.Instance.CameraRig.Shake(Mathf.Clamp01(impact / 30f));
            }
        }
    }
}
