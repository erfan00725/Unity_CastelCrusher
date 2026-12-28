using System.Collections;
using UnityEngine;

public class ProjectileLuncher : MonoBehaviour
{
    public ProjectileSpawner projectileSpawner;
    
    public float cooldown = 0.5f;

    // Seconds the catapult head takes to return to its rest rotation
    public float headResetDuration = 0.3f;
    
    public SO_AudioConfigBase audioConfig;
    
    public AudioSource luncherReleaseAudio;

    public GameObject catapultHead;

    public ProjectileSelector projectileSelector;

    private Projectile _activeProjectile;

    private Quaternion _initiateCatapultHeadRotation = Quaternion.identity;
    
    private Quaternion _initiateCatapultBodyRotation = Quaternion.identity;

    private Coroutine _headResetRoutine;

    private bool _isOnDelay = false;
    
    
    private void OnEnable()
    {
        if (projectileSelector) projectileSelector.OnSelectionChanged += HandleSelectionChanged;
    }

    private void OnDisable()
    {
        if (projectileSelector) projectileSelector.OnSelectionChanged -= HandleSelectionChanged;
    }


    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        if (catapultHead) _initiateCatapultHeadRotation = catapultHead.transform.localRotation;
        _initiateCatapultBodyRotation = transform.localRotation;
        
        LoadProjectile();
    }
    
    // The ONE place a projectile gets loaded. Every caller goes through here so the
    // guards can never disagree. CatapultManager.SetActive calls this on the newly
    // active catapult — in PerCatapult mode an inactive catapult may have had no ammo
    // for the selected type and is holding nothing.
    public void LoadProjectile()
    {
        if (_isOnDelay) return;
        _activeProjectile = projectileSpawner.InstantiateBulletSafe(projectileSelector.SelectedType);
    }
    
    public void RotateCatapultHead(float zAngle)
    {
        // A new drag takes over: cancel the return-to-rest animation so it doesn't fight the input
        if (_headResetRoutine != null)
        {
            StopCoroutine(_headResetRoutine);
            _headResetRoutine = null;
        }

        float xAngle = catapultHead.transform.localRotation.x;
        float  yAngle = catapultHead.transform.localRotation.y;
        catapultHead.transform.localRotation = Quaternion.Euler(xAngle, yAngle, zAngle);
    }

    public void RotateCatapultBody(float yAngle)
    {
        float yRot = Mathf.Clamp(yAngle, -60, 60);

        // Aim relative to the authored rest yaw so a pre-rotated catapult keeps its facing.
        Vector3 restEuler = _initiateCatapultBodyRotation.eulerAngles;
        transform.localRotation = Quaternion.Euler(restEuler.x, restEuler.y + yRot, restEuler.z);
    }

    public void CancelAim()
    {
        if (_headResetRoutine != null)
        {
            StopCoroutine(_headResetRoutine);
            _headResetRoutine = null;
        }
        if (catapultHead) catapultHead.transform.localRotation = _initiateCatapultHeadRotation;
        ResetCatapultBodyRotation();
    }

    public void ShootAndResetCatapultHeadRotation()
    {
        if (_activeProjectile)
        {
            SO_ProjectileType firedType = _activeProjectile.projectileType;   // NEW — remember before Shoot

            float mag = 1 - (Mathf.Clamp(catapultHead.transform.localRotation.eulerAngles.magnitude, 0, 60) / 60);
            if (mag > 0.1f)
            {
                if (luncherReleaseAudio && audioConfig)
                {
                    audioConfig.Play(luncherReleaseAudio, mag);
                }
                
                _activeProjectile.Shoot(mag);
                _activeProjectile = null;
                StartCoroutine(DelaySpawn(cooldown));
                
                // GDD §5.2: after the shot that empties a type, switch to the next type
                // with ammo IN THIS CATAPULT'S POOL (the predicate decides whose ammo counts).
                // TODO: change later, the ammo shouldn't switch automatically if current ammo is empty
                AmmoManager ammo = projectileSpawner ? projectileSpawner.ammoManager : null;
                if (ammo && !ammo.HasAmmo(firedType))
                {
                    projectileSelector.SelectNextWithAmmo(ammo.HasAmmo);
                }
            }
        }

        if (_headResetRoutine != null)
        {
            StopCoroutine(_headResetRoutine);
        }
        _headResetRoutine = StartCoroutine(ResetHeadRotationRoutine());
    }

    // Linearly rotates the head from its current rotation back to the rest rotation
    private IEnumerator ResetHeadRotationRoutine()
    {
        Quaternion startRotation = catapultHead.transform.localRotation;
        float elapsed = 0f;

        while (elapsed < headResetDuration)
        {
            elapsed += Time.deltaTime;
            // Linear t in [0, 1]: the same amount of rotation every second
            float t = Mathf.Clamp01(elapsed / headResetDuration);
            catapultHead.transform.localRotation = Quaternion.Slerp(startRotation, _initiateCatapultHeadRotation, t);
            yield return null;
        }

        // Snap to the exact target so no rounding residue is left behind
        catapultHead.transform.localRotation = _initiateCatapultHeadRotation;
        _headResetRoutine = null;
    }

    public void ResetCatapultBodyRotation()
    {
        transform.localRotation = _initiateCatapultBodyRotation;
    }
    
    IEnumerator DelaySpawn(float delayTime)
    {
        _isOnDelay = true;
        yield return new WaitForSeconds(delayTime);
        _isOnDelay = false;
        LoadProjectile();
    }
    
    private void HandleSelectionChanged(SO_ProjectileType type)
    {
        // also called in start of the script
        LoadProjectile();
    }
}
