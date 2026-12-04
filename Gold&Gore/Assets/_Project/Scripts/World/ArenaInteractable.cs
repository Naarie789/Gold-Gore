using System;
using UnityEngine;

namespace GoldAndGore.World
{
    public enum ArenaInteractableType
    {
        GamblingTable = 0,
        WarBell = 1,
        LoreShrine = 2
    }

    /// <summary>
    /// Interactive world prop in the arena (e.g. the Gilded Roulette Table, War Gong, or Lore Plaque).
    /// Supports raycast/proximity focus highlighting, subtle idle animation, and gameplay callbacks.
    /// </summary>
    public sealed class ArenaInteractable : MonoBehaviour
    {
        [SerializeField] private ArenaInteractableType _interactableType = ArenaInteractableType.GamblingTable;
        [SerializeField] private string _promptTitle = "Gilded Fate Table";
        [SerializeField] private string _promptAction = "Inspect the Wheel";
        [SerializeField] [Min(1f)] private float _interactionRadius = 3.8f;

        private Light _accentLight;
        private float _baseLightIntensity = 2.2f;
        private bool _isHighlighted;
        private bool _isInteractable = true;

        public ArenaInteractableType InteractableType => _interactableType;
        public string PromptTitle => _promptTitle;
        public string PromptAction => _promptAction;
        public float InteractionRadius => _interactionRadius;
        public bool IsHighlighted => _isHighlighted;
        public bool IsInteractable
        {
            get => _isInteractable;
            set => _isInteractable = value;
        }

        public event Action<ArenaInteractable> Interacted;

        public void Configure(
            ArenaInteractableType type,
            string title,
            string actionLabel,
            float interactionRadius = 3.8f,
            Light accentLight = null)
        {
            _interactableType = type;
            _promptTitle = title ?? string.Empty;
            _promptAction = actionLabel ?? string.Empty;
            _interactionRadius = Mathf.Max(1.5f, interactionRadius);
            _accentLight = accentLight;
            if (_accentLight != null)
            {
                _baseLightIntensity = _accentLight.intensity;
            }
        }

        public void SetPromptAction(string actionLabel)
        {
            _promptAction = actionLabel ?? string.Empty;
        }

        public void SetHighlighted(bool highlighted)
        {
            _isHighlighted = highlighted;
            if (_accentLight != null)
            {
                _accentLight.intensity = highlighted ? _baseLightIntensity * 1.85f : _baseLightIntensity;
            }
        }

        public bool TryInteract()
        {
            if (!_isInteractable)
            {
                return false;
            }

            Interacted?.Invoke(this);
            return true;
        }
    }

    /// <summary>
    /// Detects nearby <see cref="ArenaInteractable"/> objects via camera raycast and proximity fallback,
    /// exposing the currently focused prompt to the HUD and invoking interaction on player input.
    /// </summary>
    public sealed class PlayerInteractionController : MonoBehaviour
    {
        [SerializeField] private Transform _cameraOrigin;
        [SerializeField] [Min(1f)] private float _maxInteractDistance = 4.2f;

        private readonly Collider[] _proximityBuffer = new Collider[16];
        private ArenaInteractable _focusedInteractable;

        public ArenaInteractable FocusedInteractable => _focusedInteractable;

        public event Action<ArenaInteractable> FocusedInteractableChanged;

        public void Initialize(Transform cameraOrigin, float maxDistance = 4.2f)
        {
            _cameraOrigin = cameraOrigin != null ? cameraOrigin : transform;
            _maxInteractDistance = Mathf.Max(1.5f, maxDistance);
        }

        public void TickFocusDetection(bool allowInteraction)
        {
            ArenaInteractable nextFocus = allowInteraction ? FindBestInteractable() : null;
            if (nextFocus == _focusedInteractable)
            {
                return;
            }

            if (_focusedInteractable != null)
            {
                _focusedInteractable.SetHighlighted(false);
            }

            _focusedInteractable = nextFocus;
            if (_focusedInteractable != null)
            {
                _focusedInteractable.SetHighlighted(true);
            }

            FocusedInteractableChanged?.Invoke(_focusedInteractable);
        }

        public bool TryInteractWithFocused()
        {
            return _focusedInteractable != null && _focusedInteractable.TryInteract();
        }

        private ArenaInteractable FindBestInteractable()
        {
            Transform origin = _cameraOrigin != null ? _cameraOrigin : transform;

            // 1. Primary center-screen raycast check
            if (Physics.Raycast(origin.position, origin.forward, out RaycastHit hit, _maxInteractDistance, ~0, QueryTriggerInteraction.Collide))
            {
                ArenaInteractable hitInteractable = hit.collider.GetComponentInParent<ArenaInteractable>();
                if (hitInteractable != null && hitInteractable.isActiveAndEnabled && hitInteractable.IsInteractable)
                {
                    return hitInteractable;
                }
            }

            // 2. Proximity sphere + forward cone check so low-poly props without tight mesh colliders still respond smoothly
            int count = Physics.OverlapSphereNonAlloc(origin.position, _maxInteractDistance, _proximityBuffer, ~0, QueryTriggerInteraction.Collide);
            ArenaInteractable best = null;
            float bestScore = -1f;

            for (int i = 0; i < count; i++)
            {
                Collider col = _proximityBuffer[i];
                if (col == null)
                {
                    continue;
                }

                ArenaInteractable candidate = col.GetComponentInParent<ArenaInteractable>();
                if (candidate == null || !candidate.isActiveAndEnabled || !candidate.IsInteractable)
                {
                    continue;
                }

                Vector3 toCandidate = candidate.transform.position - origin.position;
                float dist = toCandidate.magnitude;
                if (dist > candidate.InteractionRadius)
                {
                    continue;
                }

                float dot = dist > 0.01f ? Vector3.Dot(origin.forward, toCandidate / dist) : 1f;
                if (dot < 0.35f)
                {
                    continue;
                }

                float score = dot - (dist * 0.08f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = candidate;
                }
            }

            return best;
        }
    }
}
