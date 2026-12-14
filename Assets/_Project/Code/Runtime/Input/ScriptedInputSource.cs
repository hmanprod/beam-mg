using System;
using UnityEngine;

namespace BeamMG.Runtime.Input
{
    [Serializable]
    public struct InputKeyframe
    {
        public float Time;
        public float Throttle;
        public float Steering;
        public float Brake;
        public float Handbrake;
    }

    /// <summary>Entrées interpolées à partir de keyframes (scénarios JSON).</summary>
    public sealed class ScriptedInputSource : IVehicleInputSource
    {
        public InputKeyframe[] Keyframes = Array.Empty<InputKeyframe>();

        public float Throttle { get; private set; }
        public float Steering { get; private set; }
        public float Brake { get; private set; }
        public float Handbrake { get; private set; }

        public void SetTime(float time)
        {
            if (Keyframes == null || Keyframes.Length == 0)
            {
                Throttle = Steering = Brake = Handbrake = 0f;
                return;
            }

            InputKeyframe previous = Keyframes[0];
            if (time <= previous.Time)
            {
                Apply(previous);
                return;
            }

            for (int i = 1; i < Keyframes.Length; i++)
            {
                InputKeyframe next = Keyframes[i];
                if (time <= next.Time)
                {
                    float span = next.Time - previous.Time;
                    float t = span > 1e-5f ? Mathf.Clamp01((time - previous.Time) / span) : 1f;
                    Throttle = Mathf.Lerp(previous.Throttle, next.Throttle, t);
                    Steering = Mathf.Lerp(previous.Steering, next.Steering, t);
                    Brake = Mathf.Lerp(previous.Brake, next.Brake, t);
                    Handbrake = Mathf.Lerp(previous.Handbrake, next.Handbrake, t);
                    return;
                }

                previous = next;
            }

            Apply(previous);
        }

        private void Apply(InputKeyframe frame)
        {
            Throttle = frame.Throttle;
            Steering = frame.Steering;
            Brake = frame.Brake;
            Handbrake = frame.Handbrake;
        }
    }
}
