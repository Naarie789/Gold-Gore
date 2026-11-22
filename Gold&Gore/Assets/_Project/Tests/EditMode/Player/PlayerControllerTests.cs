using GoldAndGore.Core;
using GoldAndGore.Player;
using GoldAndGore.Stats;
using NUnit.Framework;
using UnityEngine;

namespace GoldAndGore.Tests.EditMode.Player
{
    [TestFixture]
    public sealed class PlayerControllerTests
    {
        [Test]
        public void FirstPersonCameraController_RotatesYawOnBody_ClampsPitchOnPivot_AndGatesOnRunState()
        {
            var playerGo = new GameObject("RioPlayer");
            try
            {
                var runState = playerGo.AddComponent<RunStateController>();
                runState.Initialize(RunState.Playing);

                var health = playerGo.AddComponent<HealthComponent>();
                health.Initialize(new RuntimeStatBlock(), runState);

                var cameraController = playerGo.AddComponent<FirstPersonCameraController>();
                cameraController.LookSensitivity = 1f;
                cameraController.Initialize(playerGo.transform, null, runState, health);

                // Rotate right +45 deg yaw, look up +30 deg input -> pitch -30 deg
                cameraController.ApplyLookInput(new Vector2(45f, 30f));
                Assert.AreEqual(45f, playerGo.transform.eulerAngles.y, 0.01f);
                Assert.AreEqual(-30f, cameraController.CurrentPitch, 0.01f);

                // Extreme vertical input clamps pitch within [-85, 85]
                cameraController.ApplyLookInput(new Vector2(0f, -500f));
                Assert.AreEqual(85f, cameraController.CurrentPitch, 0.01f);

                // Entering Intermission (for roulette menu) gates look rotation
                runState.TrySetState(RunState.Intermission);
                cameraController.ApplyLookInput(new Vector2(90f, 50f));
                Assert.AreEqual(45f, playerGo.transform.eulerAngles.y, 0.01f);
                Assert.AreEqual(85f, cameraController.CurrentPitch, 0.01f);
            }
            finally
            {
                Object.DestroyImmediate(playerGo);
            }
        }

        [Test]
        public void FirstPersonCameraController_AutoAttachesUntaggedOrthographicSceneCamera_ToFirstPersonPivot()
        {
            var sceneCamGo = new GameObject("Camera"); // Untagged, like Slavica Free 2022 Version camera
            var playerGo = new GameObject("Rio_Player");
            try
            {
                Camera cam = sceneCamGo.AddComponent<Camera>();
                cam.tag = "Untagged";
                cam.orthographic = true;
                sceneCamGo.transform.position = new Vector3(12f, 43f, 45f);

                var cameraController = playerGo.AddComponent<FirstPersonCameraController>();
                cameraController.Initialize(playerGo.transform, null);

                Assert.AreSame(cam, cameraController.FirstPersonCamera);
                Assert.AreSame(cameraController.CameraPivot, cam.transform.parent);
                Assert.AreEqual(Vector3.zero, cam.transform.localPosition);
                Assert.IsFalse(cam.orthographic);
                Assert.AreEqual("MainCamera", cam.tag);
            }
            finally
            {
                Object.DestroyImmediate(playerGo);
                if (sceneCamGo != null)
                {
                    Object.DestroyImmediate(sceneCamGo);
                }
            }
        }

        [Test]
        public void PlayerMovementController_ReflectsMovementSpeedStatChanges_NormalizesDiagonal_AndGatesWhenDead()
        {
            var playerGo = new GameObject("RioPlayer");
            try
            {
                var runState = playerGo.AddComponent<RunStateController>();
                runState.Initialize(RunState.Playing);

                var stats = new RuntimeStatBlock(); // Default MovementSpeed = 6.0
                var health = playerGo.AddComponent<HealthComponent>();
                health.Initialize(stats, runState);

                var movement = playerGo.AddComponent<PlayerMovementController>();
                movement.Initialize(stats, runState, health);

                // Forward movement at base speed (6.0)
                Vector3 forwardVel = movement.ComputeHorizontalVelocity(new Vector2(0f, 1f), isSprinting: false);
                Assert.AreEqual(6f, forwardVel.magnitude, 0.001f);

                // Diagonal input (1, 1) is clamped to magnitude 1 -> speed still 6.0
                Vector3 diagonalVel = movement.ComputeHorizontalVelocity(new Vector2(1f, 1f), isSprinting: false);
                Assert.AreEqual(6f, diagonalVel.magnitude, 0.001f);

                // Apply a +4 MovementSpeed flat modifier (e.g. from roulette win) -> speed becomes 10.0
                stats.AddModifier(new StatModifier(StatType.MovementSpeed, StatModifierOperation.Flat, 4f));
                Vector3 boostedVel = movement.ComputeHorizontalVelocity(new Vector2(0f, 1f), isSprinting: false);
                Assert.AreEqual(10f, boostedVel.magnitude, 0.001f);

                // Kill player -> movement is gated to zero
                health.ApplyDamage(999f);
                Assert.IsFalse(health.IsAlive);
                Vector3 deadVel = movement.ComputeHorizontalVelocity(new Vector2(0f, 1f), isSprinting: true);
                Assert.AreEqual(0f, deadVel.magnitude, 0.001f);
            }
            finally
            {
                Object.DestroyImmediate(playerGo);
            }
        }

        [Test]
        public void PlayerMovementController_DashMultipliesSpeed_RespectsDurationAndCooldown()
        {
            var playerGo = new GameObject("RioPlayer");
            try
            {
                var runState = playerGo.AddComponent<RunStateController>();
                runState.Initialize(RunState.Playing);

                var stats = new RuntimeStatBlock(); // Base MovementSpeed = 6.0
                var health = playerGo.AddComponent<HealthComponent>();
                health.Initialize(stats, runState);

                var movement = playerGo.AddComponent<PlayerMovementController>();
                movement.Initialize(stats, runState, health);

                Assert.IsTrue(movement.CanStartDash());
                Assert.IsTrue(movement.TryStartDash(new Vector2(1f, 0f)));
                Assert.IsTrue(movement.IsDashing);
                Assert.IsFalse(movement.CanStartDash());

                // During dash, velocity is boosted well above normal walk/sprint speed (6 * 2.85 = 17.1)
                Vector3 dashVel = movement.ComputeHorizontalVelocity(Vector2.zero, isSprinting: false);
                Assert.Greater(dashVel.magnitude, 15f);

                // Advance past dash duration (0.25s > 0.22s) -> dash ends, cooldown still active
                movement.StepMovement(Vector2.zero, isSprinting: false, jumpPressed: false, deltaTime: 0.25f);
                Assert.IsFalse(movement.IsDashing);
                Assert.Greater(movement.DashCooldownRemaining, 0f);
                Assert.IsFalse(movement.TryStartDash(Vector2.up));

                // Advance past remaining cooldown (1.5s) -> dash can be used again
                movement.StepMovement(Vector2.zero, isSprinting: false, jumpPressed: false, deltaTime: 1.5f);
                Assert.IsTrue(movement.CanStartDash());
            }
            finally
            {
                Object.DestroyImmediate(playerGo);
            }
        }

        [Test]
        public void PlayerActor_TransitionsRunStateToGameOverOnPlayerDeath()
        {
            var playerGo = new GameObject("RioPlayer");
            try
            {
                var runState = playerGo.AddComponent<RunStateController>();
                runState.Initialize(RunState.Playing);

                var actor = playerGo.AddComponent<PlayerActor>();
                actor.Initialize(runStateController: runState);

                Assert.AreEqual(RunState.Playing, runState.CurrentState);
                Assert.IsTrue(actor.Health.IsAlive);

                // Deal lethal damage to Rio
                actor.Health.ApplyDamage(actor.Health.MaxHealth + 50f);

                Assert.IsFalse(actor.Health.IsAlive);
                Assert.AreEqual(RunState.GameOver, runState.CurrentState);
            }
            finally
            {
                Object.DestroyImmediate(playerGo);
            }
        }
    }
}
