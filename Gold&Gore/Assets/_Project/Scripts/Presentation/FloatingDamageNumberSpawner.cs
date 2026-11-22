using UnityEngine;

namespace GoldAndGore.Presentation
{
    /// <summary>
    /// Spawns rising 3D billboarded damage numbers in the arena:
    /// crisp White numbers for standard melee hits, larger Gold-Yellow numbers with an exclamation mark for Critical Hits,
    /// and a Gold "PARRIED!" popup when an enemy attack is parried.
    /// </summary>
    public sealed class FloatingDamageNumberSpawner : MonoBehaviour
    {
        private const float TotalLifetime = 0.72f;
        private const float FloatUpSpeed = 1.65f;

        private TextMesh _textMesh;
        private Color _baseColor;
        private Vector3 _baseScale;
        private Vector3 _velocity;
        private float _elapsed;
        private bool _isCritical;

        public static void SpawnDamageNumber(Vector3 worldPosition, float damageAmount, bool isCritical)
        {
            if (!Application.isPlaying || damageAmount <= 0f)
            {
                return;
            }

            int rounded = Mathf.Max(1, Mathf.RoundToInt(damageAmount));
            string text = isCritical ? $"{rounded}!" : $"{rounded}";
            Color color = isCritical
                ? new Color(1f, 0.88f, 0.16f, 1f) // Bright yellow/gold for critical hits
                : new Color(0.98f, 0.98f, 0.98f, 1f); // White for normal hits

            float scale = isCritical ? 0.145f : 0.105f;
            SpawnPopupInternal(worldPosition, text, color, scale, isCritical);
        }

        public static void SpawnStatusText(Vector3 worldPosition, string label, Color color)
        {
            if (!Application.isPlaying || string.IsNullOrEmpty(label))
            {
                return;
            }

            SpawnPopupInternal(worldPosition, label, color, 0.125f, isCritical: true);
        }

        private static void SpawnPopupInternal(Vector3 worldPosition, string label, Color color, float uniformScale, bool isCritical)
        {
            var go = new GameObject($"FloatingDamage_{label}");
            Vector3 jitter = new Vector3(
                Random.Range(-0.26f, 0.26f),
                Random.Range(0.0f, 0.22f),
                Random.Range(-0.20f, 0.20f));

            go.transform.position = worldPosition + jitter;
            go.transform.localScale = new Vector3(uniformScale, uniformScale, uniformScale);

            TextMesh tm = go.AddComponent<TextMesh>();
            tm.text = label;
            tm.fontSize = 64;
            tm.characterSize = 0.22f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontStyle = FontStyle.Bold;
            tm.color = color;

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.sortingOrder = 50;
            }

            FloatingDamageNumberSpawner behaviour = go.AddComponent<FloatingDamageNumberSpawner>();
            behaviour._textMesh = tm;
            behaviour._baseColor = color;
            behaviour._baseScale = go.transform.localScale;
            behaviour._isCritical = isCritical;
            behaviour._velocity = new Vector3(
                Random.Range(-0.45f, 0.45f),
                FloatUpSpeed + (isCritical ? 0.45f : 0f),
                Random.Range(-0.35f, 0.35f));
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            _elapsed += dt;
            float t = Mathf.Clamp01(_elapsed / TotalLifetime);

            transform.position += _velocity * dt;
            _velocity.y = Mathf.Max(0.4f, _velocity.y - (1.8f * dt));

            // Face the active first-person camera so numbers are always readable
            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector3 toLoadedCam = transform.position - cam.transform.position;
                if (toLoadedCam.sqrMagnitude > 0.001f)
                {
                    transform.rotation = Quaternion.LookRotation(toLoadedCam.normalized, Vector3.up);
                }
            }

            // Pop scale on spawn, then settle
            float scaleMult = 1f;
            if (_elapsed < 0.14f)
            {
                float popT = _elapsed / 0.14f;
                float peak = _isCritical ? 1.45f : 1.22f;
                scaleMult = Mathf.Lerp(peak, 1.0f, popT);
            }

            transform.localScale = _baseScale * scaleMult;

            if (_textMesh != null)
            {
                float alpha = t < 0.55f ? 1f : Mathf.Clamp01(1f - ((t - 0.55f) / 0.45f));
                Color c = _baseColor;
                c.a = alpha;
                _textMesh.color = c;
            }

            if (_elapsed >= TotalLifetime)
            {
                Destroy(gameObject);
            }
        }
    }
}
