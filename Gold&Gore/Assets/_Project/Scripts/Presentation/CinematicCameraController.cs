using System;
using GoldAndGore.Player;
using UnityEngine;

namespace GoldAndGore.Presentation
{
    public enum CinematicCameraMode
    {
        Inactive = 0,
        MainMenuOrbit = 1,
        IntroStorySequence = 2,
        EndRunOrbit = 3
    }

    public readonly struct StoryCaptionFrame
    {
        public readonly string ChapterHeading;
        public readonly string BodyText;
        public readonly float NormalizedProgress;

        public StoryCaptionFrame(string chapterHeading, string bodyText, float normalizedProgress)
        {
            ChapterHeading = chapterHeading;
            BodyText = bodyText;
            NormalizedProgress = normalizedProgress;
        }
    }

    /// <summary>
    /// Drives cinematic camera modes and transitions over the low-poly Slavic arena:
    /// - Live 3D Main Menu Vista Orbit circling the square and Gilded Fate Table.
    /// - 3-Chapter Story Intro Cinematic smoothly transitioning directly into Rio's First-Person eyes.
    /// - Dramatic Death / Victory pull-back framing.
    /// </summary>
    public sealed class CinematicCameraController : MonoBehaviour
    {
        private const float IntroDurationSeconds = 9.6f;

        private FirstPersonCameraController _fpCameraController;
        private Camera _camera;
        private Transform _playerPivot;
        private Vector3 _arenaFocalPoint;
        private Vector3 _tableFocalPoint;

        private CinematicCameraMode _mode = CinematicCameraMode.Inactive;
        private float _modeTimer;
        private float _orbitAngleDegrees;
        private Action _onIntroCompleted;

        public CinematicCameraMode CurrentMode => _mode;
        public bool IsPlayingIntro => _mode == CinematicCameraMode.IntroStorySequence;
        public float IntroNormalizedProgress =>
            _mode == CinematicCameraMode.IntroStorySequence
                ? Mathf.Clamp01(_modeTimer / IntroDurationSeconds)
                : 0f;

        public event Action<StoryCaptionFrame> IntroCaptionUpdated;
        public event Action IntroCompleted;

        public void Initialize(
            FirstPersonCameraController fpCameraController,
            Vector3 arenaCenter,
            Vector3 tablePosition)
        {
            _fpCameraController = fpCameraController;
            _camera = fpCameraController != null ? fpCameraController.FirstPersonCamera : Camera.main;
            _playerPivot = fpCameraController != null ? fpCameraController.CameraPivot : null;
            _arenaFocalPoint = arenaCenter + new Vector3(0f, 1.4f, 0f);
            _tableFocalPoint = tablePosition + new Vector3(0f, 0.9f, 0f);
        }

        private void LateUpdate()
        {
            if (_mode == CinematicCameraMode.Inactive)
            {
                return;
            }

            TickCinematic(Time.unscaledDeltaTime);
        }

        public void StartMainMenuOrbit()
        {
            _mode = CinematicCameraMode.MainMenuOrbit;
            _modeTimer = 0f;
            _orbitAngleDegrees = 25f;
            EngageCinematicCamera();
            TickCinematic(0f);
        }

        public void StartIntroCinematic(Action onCompleted = null)
        {
            _onIntroCompleted = onCompleted;
            _mode = CinematicCameraMode.IntroStorySequence;
            _modeTimer = 0f;
            EngageCinematicCamera();
            TickCinematic(0f);
        }

        public void StartEndRunOrbit()
        {
            _mode = CinematicCameraMode.EndRunOrbit;
            _modeTimer = 0f;
            _orbitAngleDegrees = _playerPivot != null ? _playerPivot.eulerAngles.y + 180f : 0f;
            EngageCinematicCamera();
            TickCinematic(0f);
        }

        public void ReturnToFirstPerson()
        {
            _mode = CinematicCameraMode.Inactive;
            _onIntroCompleted = null;
            if (_fpCameraController != null)
            {
                _fpCameraController.SetCinematicOverride(false);
            }
        }

        public void SkipIntroCinematic()
        {
            if (_mode != CinematicCameraMode.IntroStorySequence)
            {
                return;
            }

            CompleteIntroInternal();
        }

        public void TickCinematic(float deltaTime)
        {
            if (_mode == CinematicCameraMode.Inactive)
            {
                return;
            }

            if (deltaTime > 0f)
            {
                _modeTimer += deltaTime;
            }

            if (_camera == null && _fpCameraController != null)
            {
                _camera = _fpCameraController.FirstPersonCamera;
            }

            switch (_mode)
            {
                case CinematicCameraMode.MainMenuOrbit:
                    TickMainMenuOrbit(deltaTime);
                    break;
                case CinematicCameraMode.IntroStorySequence:
                    TickIntroSequence();
                    break;
                case CinematicCameraMode.EndRunOrbit:
                    TickEndRunOrbit(deltaTime);
                    break;
            }
        }

        private void EngageCinematicCamera()
        {
            if (_fpCameraController != null)
            {
                _fpCameraController.SetCinematicOverride(true);
                _camera = _fpCameraController.FirstPersonCamera;
                _playerPivot = _fpCameraController.CameraPivot;
            }

            if (_camera != null)
            {
                _camera.transform.SetParent(null, worldPositionStays: true);
                _camera.orthographic = false;
                _camera.enabled = true;
            }
        }

        private void TickMainMenuOrbit(float deltaTime)
        {
            _orbitAngleDegrees = Mathf.Repeat(_orbitAngleDegrees + (deltaTime * 8.5f), 360f);
            float rad = _orbitAngleDegrees * Mathf.Deg2Rad;
            Vector3 center = Vector3.Lerp(_arenaFocalPoint, _tableFocalPoint, 0.45f);
            Vector3 desiredPos = center + new Vector3(Mathf.Cos(rad) * 11.5f, 5.2f + Mathf.Sin(_modeTimer * 0.45f) * 0.6f, Mathf.Sin(rad) * 11.5f);

            if (_camera != null)
            {
                _camera.transform.position = desiredPos;
                _camera.transform.LookAt(center + Vector3.up * 0.2f);
                _camera.fieldOfView = 60f;
            }
        }

        private void TickIntroSequence()
        {
            float progress = Mathf.Clamp01(_modeTimer / IntroDurationSeconds);
            Vector3 eyePos = _playerPivot != null ? _playerPivot.position : (_arenaFocalPoint + new Vector3(0f, 0.2f, 0f));
            Quaternion eyeRot = _playerPivot != null ? _playerPivot.rotation : Quaternion.identity;

            if (_camera != null)
            {
                if (progress < 0.36f)
                {
                    // Shot 1: High establishing sweep over the Slavic village square
                    float t = Smooth01(progress / 0.36f);
                    Vector3 start = _arenaFocalPoint + new Vector3(-13f, 8.5f, -11f);
                    Vector3 end = _arenaFocalPoint + new Vector3(9f, 6.2f, -9f);
                    _camera.transform.position = Vector3.Lerp(start, end, t);
                    _camera.transform.LookAt(_arenaFocalPoint);
                    _camera.fieldOfView = Mathf.Lerp(56f, 62f, t);
                }
                else if (progress < 0.70f)
                {
                    // Shot 2: Dramatic close pan past the Gilded Roulette Table
                    float t = Smooth01((progress - 0.36f) / 0.34f);
                    Vector3 start = _tableFocalPoint + new Vector3(3.6f, 1.8f, -2.6f);
                    Vector3 end = _tableFocalPoint + new Vector3(-3.0f, 1.4f, -2.4f);
                    _camera.transform.position = Vector3.Lerp(start, end, t);
                    _camera.transform.LookAt(_tableFocalPoint);
                    _camera.fieldOfView = Mathf.Lerp(54f, 60f, t);
                }
                else
                {
                    // Shot 3: Smooth swoop behind Rio directly into the First-Person camera eye pivot
                    float t = Smooth01((progress - 0.70f) / 0.30f);
                    Vector3 behindStart = eyePos - (eyeRot * Vector3.forward * 4.5f) + new Vector3(0f, 1.6f, 0f);
                    _camera.transform.position = Vector3.Lerp(behindStart, eyePos, t);
                    Quaternion startLook = Quaternion.LookRotation((_tableFocalPoint - behindStart).normalized, Vector3.up);
                    _camera.transform.rotation = Quaternion.Slerp(startLook, eyeRot, t);
                    float targetFov = _fpCameraController != null ? _fpCameraController.BaseFieldOfView : 72f;
                    _camera.fieldOfView = Mathf.Lerp(60f, targetFov, t);
                }
            }

            StoryCaptionFrame caption = EvaluateIntroCaption(progress);
            IntroCaptionUpdated?.Invoke(caption);

            if (_modeTimer >= IntroDurationSeconds)
            {
                CompleteIntroInternal();
            }
        }

        private void TickEndRunOrbit(float deltaTime)
        {
            _orbitAngleDegrees = Mathf.Repeat(_orbitAngleDegrees + (deltaTime * 14f), 360f);
            float rad = _orbitAngleDegrees * Mathf.Deg2Rad;
            Vector3 pivot = _playerPivot != null ? _playerPivot.position : _arenaFocalPoint;
            float pullRadius = Mathf.Lerp(2.2f, 7.5f, Mathf.Clamp01(_modeTimer / 2.2f));
            float height = Mathf.Lerp(1.2f, 4.4f, Mathf.Clamp01(_modeTimer / 2.2f));

            if (_camera != null)
            {
                _camera.transform.position = pivot + new Vector3(Mathf.Cos(rad) * pullRadius, height, Mathf.Sin(rad) * pullRadius);
                _camera.transform.LookAt(pivot);
            }
        }

        private void CompleteIntroInternal()
        {
            Action callback = _onIntroCompleted;
            ReturnToFirstPerson();
            IntroCompleted?.Invoke();
            callback?.Invoke();
        }

        public static StoryCaptionFrame EvaluateIntroCaption(float progress01)
        {
            if (progress01 < 0.36f)
            {
                return new StoryCaptionFrame(
                    "I. THE BLOOD TAX OF SLAVICA",
                    "The Usurper King drained the valley in steel and coin, turning the old market square into a killing pit.",
                    progress01);
            }

            if (progress01 < 0.70f)
            {
                return new StoryCaptionFrame(
                    "II. THE GILDED WHEEL",
                    "Only the Cursed Roulette Table remains. Spin your spoils between waves — wager gold for godly strength, or bleed for hubris.",
                    progress01);
            }

            return new StoryCaptionFrame(
                "III. HUNDRED WAVES FOR A CROWN",
                "Draw your steel, Rio. Survive one hundred waves of the King's rabble, break the Usurper, and claim Gold & Gore.",
                progress01);
        }

        private static float Smooth01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - (2f * t));
        }
    }
}
