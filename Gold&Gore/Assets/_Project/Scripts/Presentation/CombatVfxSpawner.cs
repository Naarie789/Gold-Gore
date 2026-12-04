using UnityEngine;

namespace GoldAndGore.Presentation
{
    /// <summary>
    /// Procedural particle VFX spawner for Gold and Gore combat feedback:
    /// blood bursts on melee hit, gore explosions on enemy death, and metallic sparks on parry clashes.
    /// Requires no external particle prefabs.
    /// </summary>
    public static class CombatVfxSpawner
    {
        private static Material _sharedParticleMaterial;

        public static void SpawnBloodHitVfx(Vector3 worldPosition, Vector3 hitDirection)
        {
            if (!Application.isPlaying)
            {
                return;
            }

            CreateBurstParticles(
                name: "VFX_BloodHit",
                position: worldPosition,
                direction: hitDirection.sqrMagnitude > 0.01f ? hitDirection.normalized : Vector3.up,
                startColorMin: new Color(0.55f, 0.02f, 0.02f, 0.95f),
                startColorMax: new Color(0.85f, 0.08f, 0.08f, 0.95f),
                particleCount: 18,
                minSpeed: 2.2f,
                maxSpeed: 5.5f,
                minSize: 0.06f,
                maxSize: 0.15f,
                lifetime: 0.42f,
                gravityModifier: 1.4f,
                coneAngle: 45f);
        }

        public static void SpawnGoreDeathVfx(Vector3 worldPosition)
        {
            if (!Application.isPlaying)
            {
                return;
            }

            CreateBurstParticles(
                name: "VFX_GoreDeath",
                position: worldPosition + (Vector3.up * 0.9f),
                direction: Vector3.up,
                startColorMin: new Color(0.42f, 0.01f, 0.01f, 1f),
                startColorMax: new Color(0.82f, 0.06f, 0.06f, 1f),
                particleCount: 38,
                minSpeed: 2.8f,
                maxSpeed: 7.2f,
                minSize: 0.10f,
                maxSize: 0.24f,
                lifetime: 0.65f,
                gravityModifier: 1.8f,
                coneAngle: 75f);
        }

        public static void SpawnParrySparksVfx(Vector3 worldPosition, Vector3 forwardDirection)
        {
            if (!Application.isPlaying)
            {
                return;
            }

            CreateBurstParticles(
                name: "VFX_ParrySparks",
                position: worldPosition,
                direction: forwardDirection.sqrMagnitude > 0.01f ? forwardDirection.normalized : Vector3.forward,
                startColorMin: new Color(1f, 0.78f, 0.22f, 1f),
                startColorMax: new Color(1f, 0.96f, 0.65f, 1f),
                particleCount: 24,
                minSpeed: 3.5f,
                maxSpeed: 8.5f,
                minSize: 0.04f,
                maxSize: 0.10f,
                lifetime: 0.30f,
                gravityModifier: 0.9f,
                coneAngle: 55f);
        }

        public static void SpawnGoldCoinBurstVfx(Vector3 worldPosition)
        {
            if (!Application.isPlaying)
            {
                return;
            }

            CreateBurstParticles(
                name: "VFX_GoldCoins",
                position: worldPosition + (Vector3.up * 1.1f),
                direction: Vector3.up,
                startColorMin: new Color(0.92f, 0.68f, 0.14f, 1f),
                startColorMax: new Color(1f, 0.90f, 0.42f, 1f),
                particleCount: 16,
                minSpeed: 2.8f,
                maxSpeed: 6.2f,
                minSize: 0.07f,
                maxSize: 0.13f,
                lifetime: 0.72f,
                gravityModifier: 1.6f,
                coneAngle: 42f);
        }

        public static void SpawnWeaponDropBeaconVfx(Vector3 worldPosition, Color rarityColor)
        {
            if (!Application.isPlaying)
            {
                return;
            }

            CreateBurstParticles(
                name: "VFX_WeaponDropBeacon",
                position: worldPosition + (Vector3.up * 0.4f),
                direction: Vector3.up,
                startColorMin: rarityColor,
                startColorMax: Color.Lerp(rarityColor, new Color(1f, 0.94f, 0.68f, 1f), 0.5f),
                particleCount: 28,
                minSpeed: 3.2f,
                maxSpeed: 7.4f,
                minSize: 0.08f,
                maxSize: 0.16f,
                lifetime: 1.1f,
                gravityModifier: -0.25f,
                coneAngle: 18f);
        }

        public static void SpawnDashWindVfx(Vector3 worldPosition, Vector3 dashDirection)
        {
            if (!Application.isPlaying)
            {
                return;
            }

            Vector3 trailDir = dashDirection.sqrMagnitude > 0.01f ? -dashDirection.normalized : Vector3.back;
            CreateBurstParticles(
                name: "VFX_DashWind",
                position: worldPosition + (Vector3.up * 0.45f),
                direction: trailDir,
                startColorMin: new Color(0.76f, 0.70f, 0.58f, 0.65f),
                startColorMax: new Color(0.92f, 0.86f, 0.74f, 0.45f),
                particleCount: 14,
                minSpeed: 2.4f,
                maxSpeed: 5.2f,
                minSize: 0.09f,
                maxSize: 0.22f,
                lifetime: 0.35f,
                gravityModifier: 0.15f,
                coneAngle: 35f);
        }

        private static void CreateBurstParticles(
            string name,
            Vector3 position,
            Vector3 direction,
            Color startColorMin,
            Color startColorMax,
            int particleCount,
            float minSpeed,
            float maxSpeed,
            float minSize,
            float maxSize,
            float lifetime,
            float gravityModifier,
            float coneAngle)
        {
            var go = new GameObject(name);
            go.transform.position = position;
            if (direction.sqrMagnitude > 0.001f)
            {
                go.transform.rotation = Quaternion.LookRotation(direction);
            }

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(withChildren: true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.duration = lifetime + 0.1f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.6f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            main.startColor = new ParticleSystem.MinMaxGradient(startColorMin, startColorMax);
            main.gravityModifier = gravityModifier;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = particleCount + 4;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)particleCount) });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = coneAngle;
            shape.radius = 0.12f;

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

            ParticleSystemRenderer psRenderer = go.GetComponent<ParticleSystemRenderer>();
            if (psRenderer != null)
            {
                psRenderer.sharedMaterial = GetOrCreateParticleMaterial();
                psRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                psRenderer.receiveShadows = false;
            }

            ps.Play();
            Object.Destroy(go, lifetime + 0.25f);
        }

        private static Material GetOrCreateParticleMaterial()
        {
            if (_sharedParticleMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                                ?? Shader.Find("Particles/Standard Unlit")
                                ?? Shader.Find("Sprites/Default");

                if (shader != null)
                {
                    _sharedParticleMaterial = new Material(shader);
                }
            }

            return _sharedParticleMaterial;
        }
    }
}
