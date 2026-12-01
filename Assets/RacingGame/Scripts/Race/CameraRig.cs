using UnityEngine;

namespace RacingGame
{
    /// <summary>Follow camera with 4 views (C to switch), speed-based FOV, crash shake and an intro fly-over.</summary>
    public class CameraRig : MonoBehaviour
    {
        public enum View { Chase, FarChase, Hood, TopDown }

        public View CurrentView { get; private set; } = View.Chase;
        public bool InIntro { get; private set; }

        CarController target;
        Camera cam;
        float introT, introDuration, shake;
        bool snapNext = true;

        public void Init(Camera camera, CarController car)
        {
            cam = camera;
            target = car;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 2000f;
            cam.fieldOfView = 60f;
        }

        public void SetTarget(CarController car) { target = car; snapNext = true; }

        public void StartIntro(float seconds)
        {
            InIntro = true;
            introT = 0f;
            introDuration = seconds;
        }

        public void EndIntro() { InIntro = false; }

        public void Shake(float amount) { shake = Mathf.Max(shake, amount); }

        // ANI-05  Switch camera view (keyboard C): chase -> far chase -> hood -> top-down
        public void SwitchCameraView()
        {
            CurrentView = (View)(((int)CurrentView + 1) % 4);
            snapNext = true;
        }

        void LateUpdate()
        {
            if (target == null || cam == null) return;
            if (InIntro) AnimateIntroFlyover(Time.deltaTime);
            else AnimateCameraFollow(Time.deltaTime);
        }

        // ANI-15  Intro fly-over (camera orbits down from the sky to the grid before the countdown)
        void AnimateIntroFlyover(float dt)
        {
            introT += dt;
            float t = Mathf.Clamp01(introT / introDuration);
            float e = t * t * (3f - 2f * t); // smoothstep easing
            Transform car = target.transform;
            float angle = Mathf.Lerp(220f, 0f, e) * Mathf.Deg2Rad;
            float radius = Mathf.Lerp(45f, 7f, e);
            float height = Mathf.Lerp(35f, 2.8f, e);
            Vector3 back = -car.forward;
            Vector3 dir = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, Vector3.up) * back;
            cam.transform.position = car.position + dir * radius + Vector3.up * height;
            cam.transform.LookAt(car.position + Vector3.up * 1.2f);
            if (t >= 1f) { InIntro = false; snapNext = true; }
        }

        // ANI-04  Camera follow (smooth chase / hood / top-down tracking, dynamic FOV and shake)
        void AnimateCameraFollow(float dt)
        {
            if (dt <= 0f) return;
            Transform car = target.transform;
            Vector3 flatFwd = car.forward; flatFwd.y = 0f; flatFwd.Normalize();
            Vector3 desiredPos;
            Vector3 lookAt;
            float smooth = 8f;

            switch (CurrentView)
            {
                case View.FarChase:
                    desiredPos = car.position - flatFwd * 11.5f + Vector3.up * 4.6f;
                    lookAt = car.position + Vector3.up * 1.2f + flatFwd * 5f;
                    break;
                case View.Hood:
                    desiredPos = car.TransformPoint(new Vector3(0f, 1.3f, 0.9f));
                    lookAt = desiredPos + car.forward * 10f;
                    smooth = 40f;
                    break;
                case View.TopDown:
                    desiredPos = car.position + Vector3.up * 48f - flatFwd * 12f;
                    lookAt = car.position + flatFwd * 6f;
                    smooth = 5f;
                    break;
                default:
                    desiredPos = car.position - flatFwd * 7f + Vector3.up * 2.7f;
                    lookAt = car.position + Vector3.up * 1.1f + flatFwd * 4f;
                    break;
            }

            if (snapNext) { cam.transform.position = desiredPos; snapNext = false; }
            else cam.transform.position = Vector3.Lerp(cam.transform.position, desiredPos, 1f - Mathf.Exp(-smooth * dt));

            if (CurrentView == View.Hood) cam.transform.rotation = car.rotation;
            else cam.transform.LookAt(lookAt);

            // crash shake
            if (shake > 0f)
            {
                cam.transform.position += Random.insideUnitSphere * shake * 0.4f;
                shake = Mathf.Max(0f, shake - dt * 2.5f);
            }

            // speed sensation: widen the field of view at high speed / nitro
            float speed01 = Mathf.Clamp01(target.SpeedKmh / 170f);
            float fov = 60f + speed01 * 12f + (target.NitroActive ? 8f : 0f);
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fov, 1f - Mathf.Exp(-4f * dt));
        }
    }
}
