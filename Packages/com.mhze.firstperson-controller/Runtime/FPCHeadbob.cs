// Procedural headbob that oscillates the view's position and rotation using sine waves (Move, Turn; the controller puts them on the object that carries the camera, never on the camera itself). Supports multiple speed-based presets that blend smoothly between each other. Each preset defines per-axis frequency, amplitude, and phase offset for both position and rotation. Returns to the default pose when speed is below the threshold or headbob is disabled globally.

using UnityEngine;

namespace MHZE.FirstPersonController
{
    public class FPCHeadbob
    {
        private readonly FPCHeadbobSettings settings;

        /// <summary>How far the bob moves the view now, in its own axes (metres).</summary>
        public Vector3 Move { get; private set; }

        /// <summary>How far it turns it now.</summary>
        public Quaternion Turn { get; private set; } = Quaternion.identity;

        private Vector3 positionPhase;
        private Vector3 rotationPhase;
        private float bobIntensity;
        private int currentPresetIndex;

        private Vector3 currentPositionFrequency;
        private Vector3 currentRotationFrequency;
        private Vector3 currentPositionPhaseOffset;
        private Vector3 currentRotationPhaseOffset;
        private Vector3 currentPositionAmplitude;
        private Vector3 currentRotationAmplitude;

        public FPCHeadbob(FPCHeadbobSettings settings)
        {
            this.settings = settings;

            if (settings != null && settings.presets.Count > 0)
            {
                ApplyPresetImmediate(settings.presets[0]);
                currentPresetIndex = 0;
            }
        }

        public void Update(float speed, bool isGrounded, float deltaTime)
        {
            if (settings == null)
                return;

            if (!settings.enabled)
            {
                if (bobIntensity > 0f)
                    SnapToDefault();
                return;
            }

            FPCHeadbobPreset targetPreset = SelectPreset(speed, isGrounded);
            InterpolateTowards(targetPreset, deltaTime);

            float targetIntensity = targetPreset.minSpeed > 0.001f
                ? Mathf.Clamp01(speed / targetPreset.minSpeed)
                : 1f;

            bobIntensity = Mathf.Lerp(bobIntensity, targetIntensity, settings.smoothing * deltaTime);

            if (bobIntensity > 0.005f)
            {
                positionPhase.x += currentPositionFrequency.x * deltaTime;
                positionPhase.y += currentPositionFrequency.y * deltaTime;
                positionPhase.z += currentPositionFrequency.z * deltaTime;
                rotationPhase.x += currentRotationFrequency.x * deltaTime;
                rotationPhase.y += currentRotationFrequency.y * deltaTime;
                rotationPhase.z += currentRotationFrequency.z * deltaTime;

                Move = CalculatePositionOffset() * bobIntensity;
                Turn = Quaternion.Euler(CalculateRotationOffset() * bobIntensity);
            }
            else if (HasOffset())
            {
                ReturnToDefault(deltaTime);
            }
            else
            {
                positionPhase = Vector3.zero;
                rotationPhase = Vector3.zero;
            }

            if (settings.debugLogging)
            {
                Debug.Log(
                    $"[FPC Headbob] Preset[{currentPresetIndex}] Spd={speed:F2} Int={bobIntensity:F3} " +
                    $"PosAmp={currentPositionAmplitude} RotAmp={currentRotationAmplitude}");
            }
        }

        public void Snap()
        {
            SnapToDefault();
        }

        private Vector3 CalculatePositionOffset()
        {
            return new Vector3(
                Mathf.Sin(positionPhase.x + currentPositionPhaseOffset.x) * currentPositionAmplitude.x,
                Mathf.Sin(positionPhase.y + currentPositionPhaseOffset.y) * currentPositionAmplitude.y,
                Mathf.Sin(positionPhase.z + currentPositionPhaseOffset.z) * currentPositionAmplitude.z
            );
        }

        private Vector3 CalculateRotationOffset()
        {
            return new Vector3(
                Mathf.Sin(rotationPhase.x + currentRotationPhaseOffset.x) * currentRotationAmplitude.x,
                Mathf.Sin(rotationPhase.y + currentRotationPhaseOffset.y) * currentRotationAmplitude.y,
                Mathf.Sin(rotationPhase.z + currentRotationPhaseOffset.z) * currentRotationAmplitude.z
            );
        }

        private void SnapToDefault()
        {
            positionPhase = Vector3.zero;
            rotationPhase = Vector3.zero;
            bobIntensity = 0f;
            Move = Vector3.zero;
            Turn = Quaternion.identity;

            if (settings != null && settings.presets.Count > 0)
            {
                ApplyPresetImmediate(settings.presets[0]);
                currentPresetIndex = 0;
            }
        }

        private bool HasOffset()
        {
            return Move != Vector3.zero || Turn != Quaternion.identity;
        }

        private void ReturnToDefault(float deltaTime)
        {
            float t = Mathf.Clamp01(settings.smoothing * deltaTime);
            Move = Move.sqrMagnitude < 1e-8f ? Vector3.zero : Vector3.Lerp(Move, Vector3.zero, t);
            Turn = Quaternion.Angle(Turn, Quaternion.identity) < 0.2f ? Quaternion.identity : Quaternion.Slerp(Turn, Quaternion.identity, t);
        }

        private void InterpolateTowards(FPCHeadbobPreset target, float deltaTime)
        {
            float t = Mathf.Clamp01(settings.smoothing * deltaTime);
            currentPositionFrequency = Vector3.Lerp(currentPositionFrequency, target.positionFrequency, t);
            currentRotationFrequency = Vector3.Lerp(currentRotationFrequency, target.rotationFrequency, t);
            currentPositionPhaseOffset = Vector3.Lerp(currentPositionPhaseOffset, target.positionPhaseOffset, t);
            currentRotationPhaseOffset = Vector3.Lerp(currentRotationPhaseOffset, target.rotationPhaseOffset, t);
            currentPositionAmplitude = Vector3.Lerp(currentPositionAmplitude, target.positionAmplitude, t);
            currentRotationAmplitude = Vector3.Lerp(currentRotationAmplitude, target.rotationAmplitude, t);
        }

        private void ApplyPresetImmediate(FPCHeadbobPreset preset)
        {
            currentPositionFrequency = preset.positionFrequency;
            currentRotationFrequency = preset.rotationFrequency;
            currentPositionPhaseOffset = preset.positionPhaseOffset;
            currentRotationPhaseOffset = preset.rotationPhaseOffset;
            currentPositionAmplitude = preset.positionAmplitude;
            currentRotationAmplitude = preset.rotationAmplitude;
        }

        private FPCHeadbobPreset SelectPreset(float speed, bool isGrounded)
        {
            FPCHeadbobPreset best = settings.presets[0];
            currentPresetIndex = 0;

            if (!isGrounded)
                return best;

            if (speed >= settings.minSpeed)
            {
                for (int i = 0; i < settings.presets.Count; i++)
                {
                    if (speed >= settings.presets[i].minSpeed)
                    {
                        best = settings.presets[i];
                        currentPresetIndex = i;
                    }
                }
            }

            return best;
        }
    }
}
