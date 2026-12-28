using UnityEngine;

public class ExplosionSoundManager : MonoBehaviour
{
    public SO_AudioConfigBase audioConfig;

    private AudioSource _audioSource;

    private void Awake() => _audioSource = GetComponent<AudioSource>();

    public void PlayExplosionSound(float volumeMagnitude = 1f)
    {
        if (!_audioSource || !audioConfig || audioConfig.clips.Length == 0) return;

        // The exploding object is destroyed almost immediately; play on a detached
        // AudioSource so the clip is not cut off when its owner disappears.
        GameObject soundObject = new GameObject("ExplosionSound");
        soundObject.transform.position = transform.position;
        AudioSource source = soundObject.AddComponent<AudioSource>();
        source.outputAudioMixerGroup = _audioSource.outputAudioMixerGroup;
        source.spatialBlend = _audioSource.spatialBlend;
        source.priority = _audioSource.priority;
        source.rolloffMode = _audioSource.rolloffMode;
        source.minDistance = _audioSource.minDistance;
        source.maxDistance = _audioSource.maxDistance;
        source.dopplerLevel = _audioSource.dopplerLevel;

        audioConfig.Play(source, volumeMagnitude);
        Destroy(soundObject, source.clip.length / Mathf.Abs(source.pitch) + 0.1f);
    }
}