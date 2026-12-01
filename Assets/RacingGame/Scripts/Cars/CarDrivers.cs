using UnityEngine;

namespace RacingGame
{
    /// <summary>Something that "drives" a car by producing throttle / steer / handbrake / nitro values.</summary>
    public abstract class CarDriver
    {
        public float Throttle;     // -1 (brake/reverse) .. 1 (accelerate)
        public float Steer;        // -1 (left) .. 1 (right)
        public bool Handbrake;
        public bool NitroHeld;
        public abstract void Tick(CarController car, float dt);
    }

    /// <summary>Human player: keyboard / gamepad.</summary>
    public class PlayerDriver : CarDriver
    {
        // ANI-22  Player keyboard driving: W/S/A/D or arrows, Space = handbrake, Shift = nitro
        public override void Tick(CarController car, float dt)
        {
            Throttle = GameInput.Throttle;
            // smooth the digital keyboard steering so the car does not jerk
            Steer = Mathf.MoveTowards(Steer, GameInput.Steer, dt * 4.5f);
            Handbrake = GameInput.Handbrake;
            NitroHeld = GameInput.Nitro;
        }
    }

    /// <summary>
    /// Computer opponent. Follows the track centre line with a lane offset, looks ahead to slow down
    /// for corners, uses nitro on straights and recovers itself when stuck.
    /// </summary>
    public class OpponentDriver : CarDriver
    {
        readonly TrackBuilder track;
        readonly float laneOffset, skill, phase;
        float boost = 1f;
        public float Boost => boost;
        float stuckTimer, reverseTimer;
        int stuckCount;

        public OpponentDriver(TrackBuilder track, float laneOffset, float skill, float phase)
        {
            this.track = track;
            this.laneOffset = laneOffset;
            this.skill = skill;
            this.phase = phase;
        }

        // ANI-03  Opponent driving: steer toward a look-ahead point, brake for corners, recover when stuck
        public override void Tick(CarController car, float dt)
        {
            if (car.Progress == null) return;
            int idx = car.Progress.NearestIndex;
            float speed = car.Speed;

            // 1) steering toward a point ahead on the racing line
            int look = 4 + Mathf.RoundToInt(Mathf.Abs(speed) * 0.33f);
            int ti = track.Wrap(idx + look);
            float lane = laneOffset + Mathf.Sin(Time.time * 0.35f + phase) * 1.3f;
            Vector3 target = track.Points[ti] + track.Rights[ti] * lane;
            Vector3 local = car.transform.InverseTransformPoint(target);
            float angle = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            Steer = Mathf.MoveTowards(Steer, Mathf.Clamp(angle / 20f, -1f, 1f), dt * 6f);

            // 2) speed control: how much does the track bend in the next ~70 m?
            float curve = 0f;
            for (int k = 4; k <= 24; k += 4)
                curve = Mathf.Max(curve, Vector3.Angle(track.Tangents[idx], track.Tangents[track.Wrap(idx + k)]));
            float wet = Mathf.Lerp(0.85f, 1f, car.GripMultiplier);
            // catch-up: if the player is ahead, push harder (up to +10%) so the race stays close
            float push = 1f;
            var rm = RaceManager.Instance;
            if (rm != null && rm.Player != null && rm.Player != car)
            {
                float gap = rm.Player.Progress.TotalProgress - car.Progress.TotalProgress; // in 3 m samples
                push = 1f + Mathf.Clamp01(gap / 60f) * 0.10f;
            }
            float desired = Mathf.Lerp(car.MaxSpeed * skill * push, car.MaxSpeed * 0.55f * wet * push, Mathf.InverseLerp(12f, 80f, curve));
            boost = push;

            if (speed < desired - 1f) Throttle = 1f;
            else if (speed > desired + 2.5f) Throttle = -0.7f;
            else Throttle = 0.2f;
            Handbrake = false;
            NitroHeld = (curve < 8f && car.Nitro > 0.25f && speed > 12f) || (boost > 1.04f && curve < 15f && car.Nitro > 0.1f);

            // 3) stuck recovery: reverse out, and respawn after repeated failures
            if (reverseTimer > 0f)
            {
                reverseTimer -= dt;
                Throttle = -1f;
                Steer = -Steer;
                NitroHeld = false;
                return;
            }
            if (car.ControlsEnabled && Mathf.Abs(speed) < 1.5f) stuckTimer += dt; else stuckTimer = 0f;
            if (stuckTimer > 1.5f)
            {
                stuckTimer = 0f;
                reverseTimer = 1.2f;
                if (++stuckCount >= 3 && RaceManager.Instance != null)
                {
                    stuckCount = 0;
                    reverseTimer = 0f;
                    RaceManager.Instance.RespawnCar(car);
                }
            }
            if (car.ControlsEnabled && (car.Progress.DistanceFromCentre > 30f || car.Progress.WrongWay) && RaceManager.Instance != null)
                RaceManager.Instance.RespawnCar(car);
        }
    }
}
