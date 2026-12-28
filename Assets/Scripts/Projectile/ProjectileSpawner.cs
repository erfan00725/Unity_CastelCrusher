using UnityEngine;

public class ProjectileSpawner : MonoBehaviour
{
    public ProjectileSelector projectileSelector;
    public AmmoManager ammoManager;

    private Projectile _currentProjectile;
    private bool _isSwitching;
    
    private Projectile InstantiateBullet(SO_ProjectileType type)
    {
        // No global auto-switch here — an INACTIVE catapult must never change the
        // global selection. The active launcher auto-switches after a shot (3.4).
        if (!type || !type.prefab || !ammoManager.HasAmmo(type))
        {
            return null;
        }
        
        Projectile currentProjectile = Instantiate(type.prefab, transform.position, transform.rotation, transform);
        currentProjectile.ammoManager = ammoManager;
        currentProjectile.projectileType = type;   // the projectile remembers what it is (3.2)

        return currentProjectile;
    }
    
    public Projectile InstantiateBulletSafe(SO_ProjectileType pType = null)
    {
        // Guard against re-entrant calls: selection events can re-enter synchronously.
        if (_isSwitching)
        {
            return _currentProjectile;
        }

        _isSwitching = true;

        // Replace the loaded projectile only if it hasn't been launched yet.
        // Projectile.Shoot() unparents the instance, so launched bullets are no
        // longer children of this spawner and must not be destroyed here.
        if (_currentProjectile && _currentProjectile.transform.parent == transform)
        {
            // Deactivate before the deferred Destroy: two live colliders at the same
            // spot trigger OnCollisionEnter on the new projectile and destroy it.
            _currentProjectile.gameObject.SetActive(false);
            Destroy(_currentProjectile.gameObject);
        }

        _currentProjectile = InstantiateBullet(pType ?? projectileSelector.SelectedType);

        _isSwitching = false;
        
        return _currentProjectile;
    }
}
