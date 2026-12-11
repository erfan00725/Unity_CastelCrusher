using System;
using UnityEngine;
using System.Collections.Generic;
using Core;

// NOTE: AmmoManager might need refactor in future

// Holds a REFERENCE to the level's ammo pool (built by CatapultManager) and
// re-raises its changes for the UI. Deliberately cannot create or select types —
// that is CatapultManager/ProjectileSelector's job.
public class AmmoManager : MonoBehaviour
{
    public ProjectileSelector projectileSelector;   // read-only use: answer "is the selected type available?"

    public event Action<SO_ProjectileType, int> OnAmmoChanged;

    private AmmoPool<SO_ProjectileType> _pool;

    public void AttachPool(AmmoPool<SO_ProjectileType> pool)
    {
        if (_pool != null) _pool.OnChanged -= HandlePoolChanged;   // re-attach must not double-subscribe
        _pool = pool;
        _pool.OnChanged += HandlePoolChanged;
    }

    // Re-raise in the SAME signature the UI already knows, so the carousel needs no changes.
    private void HandlePoolChanged(SO_ProjectileType type, int remaining)
    {
        OnAmmoChanged?.Invoke(type, remaining);
    }

    public bool HasAmmo(SO_ProjectileType type)
    {
        return type && _pool != null && _pool.Has(type);
    }

    public int GetRemaining(SO_ProjectileType type)
    {
        return type && _pool != null ? _pool.Get(type) : 0;
    }

    public int Consume(SO_ProjectileType type)
    {
        return _pool?.Consume(type) ?? 0;
    }
}
