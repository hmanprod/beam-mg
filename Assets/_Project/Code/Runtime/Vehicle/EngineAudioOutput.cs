using BeamMG.Simulation.Audio;
using UnityEngine;
using UnityEngine.Audio;

namespace BeamMG.Runtime.Vehicle
{
    /// <summary>
    /// Sortie audio temps réel du moteur. Vit sur un GameObject enfant dédié
    /// avec son propre AudioSource pour ne pas filtrer les autres sons.
    /// OnAudioFilterRead s'exécute sur le thread audio : aucun appel Unity ici,
    /// uniquement le cœur C# pur EngineSynth.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class EngineAudioOutput : MonoBehaviour
    {
        private EngineSynth _synth;
        private EngineAudioParams _params;

        public void Initialize(int sampleRate, int cylinderCount, float idleRpm)
        {
            _synth = new EngineSynth(sampleRate, cylinderCount, idleRpm);

            AudioSource source = GetComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            source.volume = 1f;
            source.pitch = 1f;
            AudioMixerGroup engineGroup = GameAudio.EngineOutputGroup;
            if (engineGroup != null)
                source.outputAudioMixerGroup = engineGroup;

            // Clip silencieux : le filtre remplit le buffer avec la synthèse.
            int clipSamples = Mathf.Max(256, sampleRate / 10);
            AudioClip silence = AudioClip.Create("EngineSilence", clipSamples, 1, sampleRate, false);
            var zeros = new float[clipSamples];
            silence.SetData(zeros, 0);
            source.clip = silence;

            if (Application.isPlaying)
                source.Play();
        }

        public void SetParams(in EngineAudioParams parameters)
        {
            _params = parameters;
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            if (_synth == null)
                return;

            EngineAudioParams parameters = _params;
            _synth.Render(data, channels, in parameters);
        }
    }
}
