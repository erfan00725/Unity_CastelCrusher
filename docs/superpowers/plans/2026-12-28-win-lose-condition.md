# Win / Lose Conditions + Result UI — Implementation Plan

> **For the implementer (you):** This is a manual, step-by-step plan. Work top to bottom and tick each checkbox as you go.
> **Learning-project rule (`AGENTS.md`):** **you** write the code and make the scene changes. Every task explains the new Unity/C# concepts it uses.
> **No auto-commit:** after each task, stage the listed files and commit with the proposed message. Unity generates `.meta` files for new scripts/tests — stage them with the asset.
> Never hand-edit `Assets/Scenes/SampleScene.unity` or the prefab YAML; make those changes in the Unity Editor and save.

**Goal:** A level ends with **win** when every Orc is dead, or **lose** when all ammo is gone, the last shot has resolved, and no Orc died during the settle window. A full-screen result overlay shows the win score (including the unused-ammo bonus) and remaining ammo, or the lose reason and surviving Orcs, with a Retry button.

**Architecture:** A pure `Core.LevelResultRules` decides the outcome from counts and timers. A scene-level `GameManager` feeds it: an `Enemy` marker on the orc prefab reports deaths through the existing `DOHealth.OnDeath`, `CatapultManager` reports ammo summed across all pools, and `Projectile.IsLaunched` tells the manager when the last shot is still in the air. `ResultScreenUI` is a passive overlay that `GameManager` shows once. No existing gameplay script needs to know about the UI.

**Tech Stack:** Unity 6000.6 (URP), C#, TextMeshPro, existing `CastleCrusher.Core` + EditMode test asmdef. No new packages.

## Scope decisions (locked)

| Topic | Decision |
|---|---|
| "Score gained" on the win screen | The level score after adding the **unused-ammo bonus**. `ScoreManager` starts at 0 each level, so this is the score gained in this level. |
| Unused-ammo bonus | Call the existing, currently unused `ScoreManager.AddLeftoverShotBonus` on win. In `PerCatapult` mode the remaining counts of every catapult pool are added together (GDD §9). |
| Remaining ammo on the win screen | One line per projectile type in the level loadout: `displayName: remaining`, summed across all pools. Zero counts are shown too. |
| When is the player out of ammo? | Only when **every** pool has 0 (not just the active catapult's pool in `PerCatapult` mode). |
| When is lose declared? | **Not** when the last ammo is consumed. Wait while a launched projectile is still alive, then wait `loseSettleDelay` seconds (default 2s) for TNT chains / falling structures. If an Orc dies at any point before that timer ends, the player wins instead. |
| Enemy identification | A tiny `Enemy` marker component on the orc prefab root, not a Unity Tag. Future enemy prefabs only need the same component. |
| Input after the result | `ResultLayer` has a full-screen raycast-blocking backdrop. `InputController` also stops reading pointer input and cancels any in-progress drag when `GameManager.I.IsEnded` is true. `Time.timeScale` is left alone. |
| Retry | Reload the active scene with `SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex)`; scene reload rebuilds ammo, score, enemies and UI from scratch. |
| Explicitly out of scope | Stars, a Next button, main menu, pause, saved high scores, level progression, wave spawning, a new level-data field. |

## Current repo state (verified 2026-12-28)

- `Assets/Scripts/DestructableObjects/DOHealth.cs` already has `public event Action OnDeath`. It fires once (guarded by `_isDead`) and **before** `ScoreManager.I.AddScore(deathScoreValue)`. That ordering matters — see Task 7.
- `Assets/Scripts/ScoreManager.cs` already has `AddLeftoverShotBonus(IReadOnlyList<(int remaining, float multiplier)>)`, but nothing calls it, and it returns `void`.
- `Assets/Scripts/Catapult/CatapultManager.cs` builds the ammo pools in `Awake` into a local variable: one shared pool (`AmmoMode.Shared`) or one pool per catapult (`PerCatapult`). It exposes no total or per-type aggregate.
- `Assets/Scripts/Projectile/Projectile.cs` consumes ammo in `Shoot()`, but has no "launched" flag and is only destroyed after a collision (or by `ExplodeOnImpact`). A shot that never collides would otherwise stay "in flight" forever.
- `Assets/Scripts/InputController.cs` aims and launches the active catapult on every drag; it does not check for an ended level.
- `Assets/Prefabs/Enemy/character-orc.prefab`: the root already has `DOHealth` (maxHealth 50, deathScoreValue 100). The scene has 4 orc instances under `Orcs`. There are no enemy tags.
- `UIManager` only writes the HUD score. There is no result panel or win/lose logic in the scene.
- Tests live in `Assets/Tests/EditMode/` and reference `CastleCrusher.Core`. `SampleScene` is enabled in Build Settings.

## End-of-level flow

```
GameManager.Start
  └─ find every Enemy, subscribe to enemy.Health.OnDeath

OnDeath (orc dies)
  └─ GameManager._enemiesAlive--
       (DOHealth then adds the orc's death score in the same call stack)

GameManager.LateUpdate
  ├─ enemiesAlive == 0 ──────────────────────────────► Win()
  ├─ ammoRemaining > 0 ──────────────────────────────► keep playing
  ├─ a launched Projectile still exists ─────────────► keep playing, reset settle timer
  └─ no ammo, no shot in flight
       ├─ settle timer < loseSettleDelay ────────────► keep playing
       └─ settle timer >= loseSettleDelay ───────────► Lose()

Win()
  ├─ unused-ammo bonus = Σ(remaining × scorePerUnusedShot × type.scoreMultiplier)
  ├─ ScoreManager.AddLeftoverShotBonus(...)   → HUD score updates
  └─ ResultScreenUI.ShowWin(finalScore, bonus, remainingByType)

Lose()
  └─ ResultScreenUI.ShowLose(enemiesAlive)
```

## Order of work

| # | Task | Why here |
|---|---|---|
| 1 | Core rules + EditMode tests | Pure logic first; no scene dependency. |
| 2 | `Enemy` marker on the orc prefab | Gives `GameManager` a reliable way to count enemies. |
| 3 | Ammo aggregates on `CatapultManager` | Gives `GameManager` total and per-type remaining ammo. |
| 4 | Launched flag + lifetime fallback on `Projectile` | Lets `GameManager` know when the last shot is truly resolved. |
| 5 | `ScoreManager` returns the bonus it added | Needed by the win screen breakdown. |
| 6 | `ResultScreenUI` script | Build the view code before `GameManager` references it. |
| 7 | `GameManager` | The win/lose brain. |
| 8 | `InputController` lock | Closes the gameplay input path after the result. |
| 9 | Scene + UI wiring | One Editor sitting. |
| 10 | Manual QA matrix + EditMode suite | Prove the rules, especially last-shot and settle-window cases. |
| 11 | GDD sync | Last, so badges describe what actually shipped. |

---

## Task 1: Pure outcome rules + EditMode tests

**Files:**
- Create: `Assets/Scripts/Core/LevelResultRules.cs`
- Create: `Assets/Tests/EditMode/LevelResultRulesTests.cs`

**Interfaces:**
- Produces: `Core.LevelOutcome { Playing, Won, Lost }` and `Core.LevelResultRules.Evaluate(int enemiesAlive, int ammoRemaining, bool shotInFlight, float settleElapsed, float settleDelay) → LevelOutcome`.
- Consumes: nothing. Must stay free of game types because `CastleCrusher.Core` cannot reference `Assembly-CSharp`.

### What you are learning

- **Pure logic in `Core`:** a static class with no `MonoBehaviour` can be tested in milliseconds without entering Play Mode. Timing and scene code stay in `GameManager`; only the decision lives here.
- **TDD:** write the test first, watch it fail because the type does not exist yet, then add the smallest code that passes.
- **Why `shotInFlight` is separate from `ammoRemaining`:** `Shoot()` consumes ammo at launch, but the projectile can still kill the last Orc after the count reaches 0. These are two different facts.

- [ ] **Step 1: Write the failing tests**

Create `Assets/Tests/EditMode/LevelResultRulesTests.cs`:

```csharp
using Core;
using NUnit.Framework;

namespace Tests.EditMode
{
    public class LevelResultRulesTests
    {
        [Test]
        public void NoEnemiesAlive_WinsEvenWithAmmoLeft()
        {
            Assert.AreEqual(
                LevelOutcome.Won,
                LevelResultRules.Evaluate(0, 5, false, 0f, 2f));
        }

        [Test]
        public void EnemiesAlive_WithAmmoLeft_KeepsPlaying()
        {
            Assert.AreEqual(
                LevelOutcome.Playing,
                LevelResultRules.Evaluate(2, 1, false, 0f, 2f));
        }

        [Test]
        public void EnemiesAlive_NoAmmo_LastShotInFlight_KeepsPlaying()
        {
            Assert.AreEqual(
                LevelOutcome.Playing,
                LevelResultRules.Evaluate(2, 0, true, 0f, 2f));
        }

        [Test]
        public void EnemiesAlive_NoAmmo_NoShot_BeforeSettleDelay_KeepsPlaying()
        {
            Assert.AreEqual(
                LevelOutcome.Playing,
                LevelResultRules.Evaluate(2, 0, false, 1.9f, 2f));
        }

        [Test]
        public void EnemiesAlive_NoAmmo_NoShot_AtSettleDelay_Loses()
        {
            Assert.AreEqual(
                LevelOutcome.Lost,
                LevelResultRules.Evaluate(2, 0, false, 2f, 2f));
        }
    }
}
```

- [ ] **Step 2: Run the tests and confirm they fail**

Open **Window → General → Test Runner**, pick **EditMode**, click **Run All**.

Expected: the test assembly does not compile because `LevelOutcome` and `LevelResultRules` do not exist yet. That is the intended red step.

- [ ] **Step 3: Write the rule**

Create `Assets/Scripts/Core/LevelResultRules.cs`:

```csharp
namespace Core
{
    public enum LevelOutcome
    {
        Playing,
        Won,
        Lost
    }

    public static class LevelResultRules
    {
        public static LevelOutcome Evaluate(
            int enemiesAlive,
            int ammoRemaining,
            bool shotInFlight,
            float settleElapsed,
            float settleDelay)
        {
            if (enemiesAlive <= 0) return LevelOutcome.Won;

            if (ammoRemaining > 0 || shotInFlight) return LevelOutcome.Playing;

            return settleElapsed >= settleDelay ? LevelOutcome.Lost : LevelOutcome.Playing;
        }
    }
}
```

Read the priority order carefully: **win is checked first**, so a last-moment kill always beats the lose timer.

- [ ] **Step 4: Re-run the tests**

In **Test Runner → EditMode → Run All**, all 5 new tests and all existing tests must pass.

- [ ] **Step 5: Stage and commit**

```bash
git add Assets/Scripts/Core/LevelResultRules.cs Assets/Scripts/Core/LevelResultRules.cs.meta Assets/Tests/EditMode/LevelResultRulesTests.cs Assets/Tests/EditMode/LevelResultRulesTests.cs.meta
```

Proposed message: `feat(core): add win/lose outcome rules with tests`

---

## Task 2: `Enemy` marker component on the orc prefab

**Files:**
- Create: `Assets/Scripts/Enemy/Enemy.cs`
- Modify: `Assets/Prefabs/Enemy/character-orc.prefab` (in the Unity Editor, not by hand)
- Scene instances pick up the change automatically because they are prefab instances.

**Interfaces:**
- Produces: `Enemy.Health` (`DOHealth`, non-null after `Awake`).
- Consumes: `DOHealth` on the same GameObject.

### What you are learning

- **Marker component vs Tag:** a Tag is a string managed in Project Settings, so a typo fails at runtime. A component is a real type: `FindObjectsByType<Enemy>()` cannot misspell it, and a future Shield-bearer prefab can add the same component. No Tag Manager changes needed.
- **`[RequireComponent(typeof(DOHealth))]`:** Unity will not let you add `Enemy` to a GameObject that lacks `DOHealth`; it adds `DOHealth` automatically if needed. The orc root already has one, so no duplicate is created.
- **Prefab asset vs scene instance:** editing the prefab asset updates every instance in `SampleScene` (all 4 orcs). Do not add `Enemy` to each orc by hand.

- [ ] **Step 1: Create the script**

Create `Assets/Scripts/Enemy/Enemy.cs`:

```csharp
using UnityEngine;

[RequireComponent(typeof(DOHealth))]
public class Enemy : MonoBehaviour
{
    public DOHealth Health { get; private set; }

    private void Awake()
    {
        Health = GetComponent<DOHealth>();
    }
}
```

- [ ] **Step 2: Attach it to the orc prefab root**

1. In the Project window, double-click `Assets/Prefabs/Enemy/character-orc.prefab` to open it in Prefab Mode.
2. Select the root `character-orc` object.
3. **Add Component → Enemy**. Confirm the root's existing `DO_Health` component is still the only health component.
4. Save the prefab (**Ctrl+S**) and leave Prefab Mode.
5. Select `Orcs` in `SampleScene` and click each child: every instance now shows the `Enemy` component.

- [ ] **Step 3: Verify**

Console has no errors. Press Play for a moment: the existing game still behaves the same (the marker is inert until `GameManager` subscribes to it).

- [ ] **Step 4: Stage and commit**

```bash
git add Assets/Scripts/Enemy/Enemy.cs Assets/Scripts/Enemy/Enemy.cs.meta Assets/Prefabs/Enemy/character-orc.prefab
```

Proposed message: `feat(enemy): add Enemy marker to orc prefab`

---

## Task 3: Aggregate ammo in `CatapultManager`

**Files:**
- Modify: `Assets/Scripts/Catapult/CatapultManager.cs`

**Interfaces:**
- Produces:
  - `int TotalAmmoRemaining()` — total shots left across every pool.
  - `List<(SO_ProjectileType type, int remaining)> GetRemainingAmmoByType()` — per-type total for the win screen, in loadout order.
- Consumes: existing `AmmoPool<SO_ProjectileType>` instances built in `Awake`.

### What you are learning

- **Why sum over pools instead of catapults:** in `Shared` mode every catapult points at the *same* pool object. Looping over catapults and adding their ammo would count a shared pool 2–3 times. Looping over `_pools` counts a shared pool once and sums separate pools in `PerCatapult` mode.
- **Avoid per-frame allocations in the hot path:** `TotalAmmoRemaining()` is called every frame by `GameManager`; it loops over pools/types without allocating a list. `GetRemainingAmmoByType()` allocates, but only runs once on win.
- **Tuple return values:** `(SO_ProjectileType type, int remaining)` is a lightweight pair for passing read-only display data without creating a new class or ScriptableObject. The elements are named for readability at the call site.

- [ ] **Step 1: Store the types and pools as fields**

In `Assets/Scripts/Catapult/CatapultManager.cs`, next to `_catapults`, add:

```csharp
    private readonly List<SO_ProjectileType> _types = new List<SO_ProjectileType>();
    private readonly List<AmmoPool<SO_ProjectileType>> _pools = new List<AmmoPool<SO_ProjectileType>>();
```

In `Awake`, replace:

```csharp
        List<SO_ProjectileType> types = BuildTypeList();   // the ONE place the type list is built

        List<AmmoPool<SO_ProjectileType>> pools = BuildPools(types);
        AttachPools(pools);

        selector.Initialize(types);
```

with:

```csharp
        List<SO_ProjectileType> types = BuildTypeList();   // the ONE place the type list is built

        _types.AddRange(types);
        _pools.AddRange(BuildPools(types));
        AttachPools(_pools);

        selector.Initialize(types);
```

`AttachPools` keeps its existing signature and uses `_pools[i % _pools.Count]`, so no other line in `AttachPools` changes.

- [ ] **Step 2: Add the two public aggregate methods**

Add these methods to `CatapultManager` (after `PreviousCatapult` is fine):

```csharp
    public int TotalAmmoRemaining()
    {
        int total = 0;
        for (int i = 0; i < _pools.Count; i++)
        {
            total += _pools[i].TotalRemaining();
        }
        return total;
    }

    public List<(SO_ProjectileType type, int remaining)> GetRemainingAmmoByType()
    {
        var result = new List<(SO_ProjectileType type, int remaining)>();
        foreach (SO_ProjectileType type in _types)
        {
            int remaining = 0;
            for (int i = 0; i < _pools.Count; i++)
            {
                remaining += _pools[i].Get(type);
            }
            result.Add((type, remaining));
        }
        return result;
    }
```

- [ ] **Step 3: Verify nothing regressed**

Save and let Unity compile. Enter Play mode with the current `DefaultLevelData` (`Shared`, 3 types × 10):

- Fire one shot; the bottom carousel still decreases the fired type by 1 and auto-switches as before.
- Switch catapults; both still share the same ammo counts.

Do not change `DefaultLevelData` yet. The aggregate totals are asserted through the UI in Tasks 9–10.

- [ ] **Step 4: Stage and commit**

```bash
git add Assets/Scripts/Catapult/CatapultManager.cs
```

Proposed message: `feat(catapult): expose total and per-type remaining ammo`

---

## Task 4: `Projectile` launched flag + lifetime fallback

**Files:**
- Modify: `Assets/Scripts/Projectile/Projectile.cs`

**Interfaces:**
- Produces: `Projectile.IsLaunched` (`bool`, public getter), `Projectile.maxLifetime` (Inspector float, default 10).
- Consumes: existing `Shoot`, `OnCollisionEnter`, `Destroy` calls.

### What you are learning

- **Property with private setter:** `IsLaunched` can be read by `GameManager` but only `Shoot()` can change it. Loaded-but-not-fired projectiles parented under a spawner stay `false`, so scanning all `Projectile` objects does not mistake a loaded projectile for a shot in flight.
- **`Destroy(gameObject, seconds)`:** Unity's delayed destroy. Calling it after a collision already scheduled an earlier destroy is harmless — the object is gone at the first deadline. Scheduling it at launch is the safety net for a shot that flies off the map and never collides; without it, "shot in flight forever" would block the lose condition forever.
- **Why 10 seconds:** long enough for any normal arc, short enough that a lost shot eventually resolves. It is a serialized field, so tune it in the Inspector after testing on device.

- [ ] **Step 1: Add the serialized lifetime and the launched property**

Near the other public fields at the top of `Projectile`:

```csharp
    public float maxLifetime = 10f;
```

After `projectileType`, add:

```csharp
    public bool IsLaunched { get; private set; }
```

- [ ] **Step 2: Mark the projectile launched and schedule the fallback destroy**

In `Shoot`, add `IsLaunched = true;` as the first line, and schedule the destroy at the end:

```csharp
    public void Shoot(float force = 1)
    {
        IsLaunched = true;
        _rb.isKinematic = false;
        transform.SetParent(null);
        _rb.AddRelativeForce(new Vector3(-1,1,0) * (baseForcePower * force * Time.deltaTime), ForceMode.Impulse);

        CameraShakeManager cameraShakeManager = FindAnyObjectByType<CameraShakeManager>();

        if (cameraShakeManager)
        {
            cameraShakeManager.Shake(force * shakeIntensity);
        }

        if (ammoManager)
        {
            ammoManager.Consume(projectileType);   // was: DecreaseCurrentAmmo() — the "wrong type" bug
        }

        if (maxLifetime > 0f)
        {
            Destroy(gameObject, maxLifetime);
        }
    }
```

- [ ] **Step 3: Verify**

Save and compile. Play and fire a shot:

- A normal shot still disappears shortly after impact (`delayBeforeDestroy = 0.5`), not after 10 seconds.
- Fire another shot at an empty angle if possible; it must be gone no later than 10 seconds after launch.
- The loaded projectile sitting in the catapult must still be visible before firing (it has `IsLaunched == false` and no destroy timer).

- [ ] **Step 4: Stage and commit**

```bash
git add Assets/Scripts/Projectile/Projectile.cs
```

Proposed message: `feat(projectile): track launched shots and add max lifetime fallback`

---

## Task 5: Make `AddLeftoverShotBonus` return the points it added

**Files:**
- Modify: `Assets/Scripts/ScoreManager.cs`

**Interfaces:**
- Changes: `public int AddLeftoverShotBonus(IReadOnlyList<(int remaining, float multiplier)> entries)` (was `void`).
- Produces: the rounded bonus points added (0 when nothing was added).

### What you are learning

- **Changing a return type from `void` to `int`:** existing callers that ignore the result still compile; the method simply becomes useful to a caller that wants to display the breakdown. There are currently no callers, so nothing else needs editing.
- **`Mathf.RoundToInt`:** `LeftoverScoreCalculator.Compute` returns a `float`; the score is an `int`, so rounding in one place keeps the HUD score and the number shown on the win screen identical.

- [ ] **Step 1: Update the method**

Replace `AddLeftoverShotBonus` with:

```csharp
    public int AddLeftoverShotBonus(IReadOnlyList<(int remaining, float multiplier)> entries)
    {
        int bonus = Mathf.RoundToInt(LeftoverScoreCalculator.Compute(entries, scorePerUnusedShot));
        if (bonus > 0) AddScore(bonus);
        return bonus;
    }
```

- [ ] **Step 2: Verify**

Save and compile. Console has no errors. (Nothing calls this yet; the existing tests for `LeftoverScoreCalculator` still pass.)

- [ ] **Step 3: Stage and commit**

```bash
git add Assets/Scripts/ScoreManager.cs
```

Proposed message: `refactor(score): return leftover bonus from AddLeftoverShotBonus`

---

## Task 6: `ResultScreenUI` overlay script

**Files:**
- Create: `Assets/Scripts/UI/ResultScreenUI.cs`

**Interfaces:**
- Produces:
  - `void ShowWin(int finalScore, int unusedAmmoBonus, IReadOnlyList<(SO_ProjectileType type, int remaining)> remainingAmmo)`
  - `void ShowLose(int enemiesAlive)`
- Consumes: public fields wired in the scene in Task 9 (`backdrop`, `winPanel`, `losePanel`, `winScoreText`, `winBonusText`, `winAmmoText`, `loseEnemiesText`, `retryButton`).
- The component must sit on an **always-active** `ResultLayer` GameObject; it hides its children itself in `Awake`.

### What you are learning

- **Passive view:** the UI never checks game state. `GameManager` decides the outcome and calls one of two methods with plain values. That keeps scene-search/timing code out of the UI and makes the overlay easy to restyle.
- **`Button.onClick.AddListener`:** registers a runtime callback in code, so the Retry button needs no persistent Inspector event. Remove the listener in `OnDestroy` to leave no dangling reference when the scene unloads.
- **`SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex)`:** reloads the current scene by its Build Settings index. `SampleScene` is already enabled there, and reloading resets every object, ammo pool, score and UI panel.
- **Active vs inactive GameObjects:** `SetActive(false)` on children hides them completely; the root stays active so `Awake` has already run and field references stay valid. That is why the plan says: keep `ResultLayer` active, hide only its children.
- **`StringBuilder` for multi-line TMP text:** builds the ammo reminder in one allocation instead of repeated string concatenation.

- [ ] **Step 1: Create the script**

Create `Assets/Scripts/UI/ResultScreenUI.cs`:

```csharp
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class ResultScreenUI : MonoBehaviour
{
    [Header("Wiring")]
    public GameObject backdrop;
    public GameObject winPanel;
    public GameObject losePanel;
    public TMP_Text winScoreText;
    public TMP_Text winBonusText;
    public TMP_Text winAmmoText;
    public TMP_Text loseEnemiesText;
    public Button retryButton;

    private void Awake()
    {
        HideAll();
        if (retryButton) retryButton.onClick.AddListener(Retry);
    }

    private void OnDestroy()
    {
        if (retryButton) retryButton.onClick.RemoveListener(Retry);
    }

    public void ShowWin(
        int finalScore,
        int unusedAmmoBonus,
        IReadOnlyList<(SO_ProjectileType type, int remaining)> remainingAmmo)
    {
        HideAll();

        if (backdrop) backdrop.SetActive(true);
        if (winPanel) winPanel.SetActive(true);
        if (retryButton) retryButton.gameObject.SetActive(true);

        if (winScoreText) winScoreText.text = $"Final Score: {finalScore}";

        if (winBonusText)
        {
            winBonusText.gameObject.SetActive(unusedAmmoBonus > 0);
            winBonusText.text = $"+{unusedAmmoBonus} from remaining ammo";
        }

        if (winAmmoText)
        {
            var builder = new StringBuilder("Remaining ammo");
            foreach (var entry in remainingAmmo)
            {
                if (!entry.type) continue;
                builder.Append('\n').Append(entry.type.displayName).Append(": ").Append(entry.remaining);
            }
            winAmmoText.text = builder.ToString();
        }
    }

    public void ShowLose(int enemiesAlive)
    {
        HideAll();

        if (backdrop) backdrop.SetActive(true);
        if (losePanel) losePanel.SetActive(true);
        if (retryButton) retryButton.gameObject.SetActive(true);

        if (loseEnemiesText)
        {
            loseEnemiesText.text = enemiesAlive == 1
                ? "Out of ammo!\n1 orc is still standing."
                : $"Out of ammo!\n{enemiesAlive} orcs are still standing.";
        }
    }

    private void HideAll()
    {
        if (backdrop) backdrop.SetActive(false);
        if (winPanel) winPanel.SetActive(false);
        if (losePanel) losePanel.SetActive(false);
        if (retryButton) retryButton.gameObject.SetActive(false);
    }

    private static void Retry()
    {
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}
```

- [ ] **Step 2: Verify compilation**

Save and let Unity compile. No scene references exist yet, so there is nothing to see in Play mode. The script compiles on its own.

- [ ] **Step 3: Stage and commit**

```bash
git add Assets/Scripts/UI/ResultScreenUI.cs Assets/Scripts/UI/ResultScreenUI.cs.meta
```

Proposed message: `feat(ui): add win/lose result overlay view`

---

## Task 7: `GameManager` — the win/lose brain

**Files:**
- Create: `Assets/Scripts/GameManager.cs`

**Interfaces:**
- Produces: `GameManager.I` singleton, `GameManager.IsEnded`, serialized fields `catapultManager`, `resultScreen`, `loseSettleDelay`.
- Consumes: `Enemy.Health` / `DOHealth.OnDeath`, `CatapultManager.TotalAmmoRemaining()`, `CatapultManager.GetRemainingAmmoByType()`, `Projectile.IsLaunched`, `ScoreManager.AddLeftoverShotBonus`, `ResultScreenUI.ShowWin/ShowLose`, `Core.LevelResultRules.Evaluate`.

### What you are learning

- **Unity lifecycle order:** every active object's `Awake` runs before any `Start`. `GameManager.Start` can safely read `enemy.Health` because `Enemy.Awake` set it. All enemies are found with `FindObjectsByType<Enemy>(FindObjectsSortMode.None)`.
- **Why the win check runs in `LateUpdate`, not inside `HandleEnemyDied`:** `DOHealth.DieRoutine` raises `OnDeath` **before** calling `AddScore(deathScoreValue)`. If `GameManager` opened the win screen inside the death callback, the last Orc's 100 points would be missing from the final score. `LateUpdate` runs after all `Update`/physics callbacks and after the death coroutine's synchronous portion has finished adding score.
- **Why unsubscribe in `OnDestroy`:** events hold strong references to subscribers. Unsubscribing is good hygiene, even though this project only has one scene and reloads it.
- **Singleton without `DontDestroyOnLoad`:** `GameManager.I` is just a convenient read-only access point for `InputController`; it is intentionally rebuilt on every scene reload. The `if (I == this) I = null;` guard prevents an old instance from clearing a newer one during reload.
- **Event-driven death counting + polling for ammo/timing:** deaths arrive as events, while ammo count and the settle timer are cheap to check each frame. Mixing the two is simpler than inventing extra events for ammo changes and projectile destruction.
- **Zero-enemy guard:** if `Enemy` components are missing (wrong prefab wiring), the game logs an error and never shows a result screen rather than auto-winning an empty level.

- [ ] **Step 1: Create the script**

Create `Assets/Scripts/GameManager.cs`:

```csharp
using System.Collections.Generic;
using Core;
using UnityEngine;

public class GameManager : MonoBehaviour
{
    public static GameManager I { get; private set; }

    public CatapultManager catapultManager;
    public ResultScreenUI resultScreen;

    [Min(0f)] public float loseSettleDelay = 2f;

    public bool IsEnded { get; private set; }

    private readonly List<DOHealth> _enemyHealths = new List<DOHealth>();
    private int _enemiesAlive;
    private float _lossTimer;

    private void Awake()
    {
        I = this;
    }

    private void Start()
    {
        Enemy[] enemies = FindObjectsByType<Enemy>(FindObjectsSortMode.None);
        foreach (Enemy enemy in enemies)
        {
            if (!enemy.Health) continue;
            _enemyHealths.Add(enemy.Health);
            enemy.Health.OnDeath += HandleEnemyDied;
        }

        _enemiesAlive = _enemyHealths.Count;

        if (_enemiesAlive == 0)
        {
            Debug.LogError("GameManager: no Enemy components found. Win/lose checks are disabled.", this);
        }
    }

    private void OnDestroy()
    {
        foreach (DOHealth health in _enemyHealths)
        {
            if (health) health.OnDeath -= HandleEnemyDied;
        }

        if (I == this) I = null;
    }

    private void HandleEnemyDied()
    {
        _enemiesAlive = Mathf.Max(0, _enemiesAlive - 1);
    }

    private void LateUpdate()
    {
        if (IsEnded || _enemyHealths.Count == 0 || !catapultManager) return;

        if (_enemiesAlive == 0)
        {
            Win();
            return;
        }

        int ammoRemaining = catapultManager.TotalAmmoRemaining();
        bool shotInFlight = ammoRemaining == 0 && AnyShotInFlight();

        if (ammoRemaining == 0 && !shotInFlight) _lossTimer += Time.deltaTime;
        else _lossTimer = 0f;

        LevelOutcome outcome = LevelResultRules.Evaluate(
            _enemiesAlive, ammoRemaining, shotInFlight, _lossTimer, loseSettleDelay);

        if (outcome == LevelOutcome.Won) Win();
        else if (outcome == LevelOutcome.Lost) Lose();
    }

    private static bool AnyShotInFlight()
    {
        Projectile[] projectiles = FindObjectsByType<Projectile>(FindObjectsSortMode.None);
        foreach (Projectile projectile in projectiles)
        {
            if (projectile.IsLaunched) return true;
        }
        return false;
    }

    private void Win()
    {
        IsEnded = true;

        List<(SO_ProjectileType type, int remaining)> remaining = catapultManager.GetRemainingAmmoByType();

        var bonusEntries = new List<(int remaining, float multiplier)>();
        foreach (var entry in remaining)
        {
            if (entry.type) bonusEntries.Add((entry.remaining, entry.type.scoreMultiplier));
        }

        int bonus = ScoreManager.I.AddLeftoverShotBonus(bonusEntries);
        int finalScore = Mathf.RoundToInt(ScoreManager.I.GetScore());

        if (resultScreen) resultScreen.ShowWin(finalScore, bonus, remaining);
    }

    private void Lose()
    {
        IsEnded = true;

        if (resultScreen) resultScreen.ShowLose(_enemiesAlive);
    }
}
```

- [ ] **Step 2: Check three traps against the code**

1. **Win priority:** `_enemiesAlive == 0` is checked before any ammo/timer logic, and `LevelResultRules.Evaluate` checks `enemiesAlive <= 0` first too.
2. **Last-shot score:** `LateUpdate` runs after `OnDeath`; `ScoreManager.I.AddScore(100)` from the last Orc has already run before `Win()` reads the final score.
3. **All pools in `PerCatapult`:** `TotalAmmoRemaining()` sums `_pools`, not just the active catapult's pool.

- [ ] **Step 3: Verify compilation**

Save and let Unity compile. No errors expected. (The scene is wired in Task 9.)

- [ ] **Step 4: Stage and commit**

```bash
git add Assets/Scripts/GameManager.cs Assets/Scripts/GameManager.cs.meta
```

Proposed message: `feat(game): add GameManager win/lose flow`

---

## Task 8: Stop gameplay input after the level ends

**Files:**
- Modify: `Assets/Scripts/InputController.cs`

**Interfaces:**
- Consumes: `GameManager.I.IsEnded`.
- Produces: no new public API; cancels an in-progress drag and ignores pointer input after the result.

### What you are learning

- **UI raycasts alone are not enough:** the full-screen backdrop stops *new* presses on UI, but a drag that started before the overlay appeared would keep aiming/shooting after a chain reaction ends the level. Checking `IsEnded` at the top of `Update` closes that gap and resets the catapult pose.
- **Read-only dependency:** `InputController` only reads `GameManager.I.IsEnded`; it does not drive the level flow.

- [ ] **Step 1: Add the early guard**

At the top of `InputController.Update()`, before `Catapult active = ...`, insert:

```csharp
        if (GameManager.I && GameManager.I.IsEnded)
        {
            if (_dragging)
            {
                _dragging = false;
                if (_dragCatapult && _dragCatapult.launcher) _dragCatapult.launcher.CancelAim();
                _dragCatapult = null;
            }
            return;
        }
```

The rest of `Update` stays as it is.

- [ ] **Step 2: Verify compilation**

Save and compile. Enter Play mode: normal aiming still works because `IsEnded` is false until a result is declared.

- [ ] **Step 3: Stage and commit**

```bash
git add Assets/Scripts/InputController.cs
```

Proposed message: `feat(input): block aiming and firing after the level ends`

---

## Task 9: Scene wiring — result overlay, backdrop, GameManager

**Files:**
- Modify: `Assets/Scenes/SampleScene.unity` (Editor only, then save)

**Interfaces:**
- Consumes: `ResultScreenUI` fields and `GameManager` fields from Tasks 6–7.
- Produces: the wired result overlay and level-flow manager in the scene.

### What you are learning

- **uGUI draw and raycast order:** children lower in the Hierarchy are drawn on top and receive raycasts first. `ResultLayer` must be the **last child of the existing `UI` Canvas**, and `RetryButton` must come after `Backdrop` so it sits above the dimmer and is clickable.
- **Full-screen raycast blocker:** a UI `Image` with **Raycast Target** enabled intercepts pointer raycasts. `InputController.IsPointerOverUI` uses `EventSystem.RaycastAll`, so it sees the backdrop and ignores presses while the result is showing. The image can be mostly transparent/dimmed; it still blocks.
- **Active hierarchy state:** `ResultLayer` stays active in the scene. Its children (`Backdrop`, panels, Retry button) can be left active or inactive in the Editor; `ResultScreenUI.Awake` hides them. Keeping `ResultLayer` active is what lets `Awake` run and its references stay valid.
- **TMP vs legacy Text:** the project already uses TextMeshPro (`TMP_Text`) everywhere; use **UI → Text - TextMeshPro** and **UI → Button - TextMeshPro** for the new objects.

- [ ] **Step 1: Create the ResultLayer hierarchy under the existing `UI` Canvas**

In `SampleScene`, expand `UI` and create this as the **last child** of the Canvas:

```text
UI (existing Canvas)
└── ResultLayer                      [ResultScreenUI]  ← stays active
    ├── Backdrop                     Image, stretch full screen, black with ~65% alpha, Raycast Target ON
    ├── WinPanel                     Panel/Image, centered; starts inactive
    │   ├── WinTitle                 TMP: "VICTORY!"
    │   ├── WinScoreText             TMP: "Final Score: 0"
    │   ├── WinBonusText             TMP: "+0 from remaining ammo"
    │   └── WinAmmoText              TMP: "Remaining ammo"
    ├── LosePanel                    Panel/Image, centered (same size/position as WinPanel); starts inactive
    │   ├── LoseTitle                TMP: "DEFEAT"
    │   └── LoseEnemiesText          TMP: "Out of ammo!"
    └── RetryButton                  Button - TextMeshPro, label "Retry"; starts inactive
```

Practical layout notes:

- Stretch `ResultLayer` and `Backdrop` with anchors `(0,0)` to `(1,1)` and zero offsets.
- Put `WinPanel` and `LosePanel` at the same centered position; give each a `Vertical Layout Group` (or manually stack the TMP texts) so the text rows stay aligned.
- Put `RetryButton` below the centered panels (for example anchored to the middle with Y offset around `-320`, or wherever it sits cleanly under a 1920×1080 reference canvas). It is shared by both panels.
- Do not cover `RetryButton` with `Backdrop` in the Hierarchy; `RetryButton` must come after it.
- Keep `ResultLayer` **active**; set `WinPanel`, `LosePanel`, and `RetryButton` inactive in the Editor so the scene looks clean before Play.

- [ ] **Step 2: Add and wire `ResultScreenUI`**

Select `ResultLayer`, **Add Component → Result Screen UI**, then wire:

| `ResultScreenUI` field | Assign |
|---|---|
| `Backdrop` | `ResultLayer/Backdrop` |
| `Win Panel` | `ResultLayer/WinPanel` |
| `Lose Panel` | `ResultLayer/LosePanel` |
| `Win Score Text` | `ResultLayer/WinPanel/WinScoreText` |
| `Win Bonus Text` | `ResultLayer/WinPanel/WinBonusText` |
| `Win Ammo Text` | `ResultLayer/WinPanel/WinAmmoText` |
| `Lose Enemies Text` | `ResultLayer/LosePanel/LoseEnemiesText` |
| `Retry Button` | `ResultLayer/RetryButton` |

Save the scene (**Ctrl+S**).

- [ ] **Step 3: Create and wire `GameManager`**

1. Create an empty scene-root GameObject named `GameManager` (outside the `UI` Canvas).
2. **Add Component → Game Manager**.
3. Wire:
   - `Catapult Manager` → the existing scene-root `CatapultManager` object.
   - `Result Screen` → the `ResultLayer` object (drag it from the Hierarchy; it has `ResultScreenUI`).
   - `Lose Settle Delay` → `2` (the default).
4. Save `SampleScene` (**Ctrl+S**).

- [ ] **Step 4: Smoke test in Play mode**

Without changing any level data yet:

1. Enter Play mode. The result overlay must be hidden, and aiming/shooting works as before.
2. Confirm the Console has no errors (especially no `GameManager: no Enemy components found` error — that would mean Task 2 was not applied to the orc prefab).
3. Stop Play mode. Save the scene again if Unity marks it dirty.

- [ ] **Step 5: Stage and commit**

```bash
git add Assets/Scenes/SampleScene.unity
```

Proposed message: `feat(scene): wire result overlay and GameManager`

---

## Task 10: Verification matrix

**Files:** none (QA only). Undo any temporary test edits afterward.

### What you are learning

- **Testing time-dependent rules:** the highest-risk bugs are timing bugs (last shot in flight, settle window, score-before-overlay). The matrix deliberately tests each boundary, not just "win once and lose once".
- **Temporary test setup:** to force a last-shot scenario, duplicate `SampleScene` as a throwaway scene or temporarily change loadout counts in `DefaultLevelData` and/or disable extra orcs. Do **not** commit the temporary values; revert them and delete any throwaway scene.

- [ ] **Step 1: Re-run the EditMode test suite**

**Window → General → Test Runner → EditMode → Run All**. All tests (existing + the 5 new `LevelResultRulesTests`) pass.

- [ ] **Step 2: Run the Play-mode matrix**

| # | Setup | Action | Expected |
|---|---|---|---|
| 1 | Normal scene, Shared ammo (3 types × 10) | Kill all 4 Orcs while some ammo remains | Backdrop + **VICTORY!** panel appear. `Final Score` = HUD score after bonus, where bonus = Σ(remaining × 100 × type multiplier). `+N from remaining ammo` matches. `Remaining ammo` lists all 3 types with counts matching the carousel totals. |
| 2 | Same as #1, note score before the final kill | Kill the last Orc | `Final Score` includes that last Orc's 100 death points as well as the unused-ammo bonus. |
| 3 | Temporary: loadout has exactly 1 total shot, one Orc alive (or one-shot setup) | Kill the last Orc with that shot | **Win**, not lose — even though ammo is 0 while the projectile is still flying. |
| 4 | Temporary: 1 total shot, Orcs alive | Fire and miss. Watch while the projectile is in flight, then after impact | No overlay while the projectile is alive. After impact + `delayBeforeDestroy` (0.5s) + `loseSettleDelay` (2s), **DEFEAT** panel appears with the correct count of surviving Orcs. |
| 5 | Temporary: 1 total shot, Orcs alive | Hit TNT / a support so a falling block or chain kills the last Orc after ammo is already 0 but before the settle timer ends | **VICTORY!** — the win check cancels the pending lose. |
| 6 | Temporary: set `DefaultLevelData.ammoMode = PerCatapult`, 2 catapults, 1 shot per type per catapult | Empty only catapult A's pools, then switch to catapult B and fire once; then win | Emptying A alone never loses while B has ammo. Win screen's remaining counts are the **sum of both pools** (for example 2 types left in A + 1 in B = 3). Lose only after both pools are empty and settled. Revert `ammoMode` to `Shared` (0) afterward. |
| 7 | Any setup where a chain reaction kills the last Orc | Start dragging until the catapult is tilted, keep holding as the Orc dies | Overlay appears; the drag is cancelled, the catapult returns to rest, and releasing does not fire. |
| 8 | After win or lose | Click any carousel button, arrow, or drag on the world; then click **Retry** | Backdrop blocks all gameplay input. Retry reloads the scene: overlay hidden, score 0, ammo restored, all Orcs present, normal aiming works. |
| 9 | Temporary: disable the `Orcs` object(s), enter Play | Wait several seconds | Console shows the `GameManager: no Enemy components found` error; no win/lose overlay appears. Re-enable `Orcs` afterward. |

- [ ] **Step 3: Check the Console**

During every case, the Console must contain no errors or exceptions. Stop Play mode before editing the scene or assets.

---

## Task 11: GDD sync

**Files:**
- Modify: `docs/GDD.md`

Only do this after Task 10 passes. Keep the English headers and Persian body; update badges only where the implementation now exists.

### What you are learning

- **Truthful status badges:** the result overlay is not the full planned "results screen" (stars and Next are still missing), so it is `[Partial]`; win/lose rules and the leftover-shot bonus are complete, so they are `[Implemented]`.
- **GDD as source of truth:** the plan and code changed the end-of-level timing (settle window), which is a design rule, so the GDD records it.

- [ ] **Step 1: Update §9 Scoring — remaining-shots row and bullet**

In the §9 table, change the remaining-shots row's status from `[Partial]` to `[Implemented]`.

Replace the old bullet that says the leftover bonus is not called at level end with:

```markdown
- محاسبه امتیاز شلیک‌های باقی‌مانده پیاده‌سازی شده و هنگام برد، پیش از نمایش صفحه نتیجه، از طریق `LeftoverScoreCalculator` + `ScoreManager.AddLeftoverShotBonus` (با `scorePerUnusedShot = 100`) به امتیاز اضافه می‌شود. در حالت `PerCatapult` مجموع باقی‌مانده‌ی همه‌ی استخرهای منجنیق‌ها محاسبه می‌شود.
```

- [ ] **Step 2: Update §9 "شکست و برد"**

Change the heading to `### شکست و برد `[Implemented]`` and replace its two bullets with:

```markdown
- **برد:** همه دشمن‌ها نابود شدند؛ مهمات باقی‌مانده مانع برد نیست و پاداش آن به امتیاز نهایی اضافه می‌شود.
- **باخت:** همه مهمات تمام شده، هیچ پرتابه‌ای در پرواز نیست و پس از مهلت تسویه (پیش‌فرض ۲ ثانیه) هنوز دشمنی زنده است. اگر آخرین شلیک یا زنجیره تخریب در این فاصله آخرین دشمن را بکشد، برد ثبت می‌شود.
- در حالت `PerCatapult` باخت فقط وقتی رخ می‌دهد که مهمات همه منجنیق‌ها تمام شده باشد.
```

- [ ] **Step 3: Update §10 Meta & UI — result screen row**

Replace the `صفحه نتایج` row (currently `[Planned]`) with:

```markdown
| صفحه نتیجه (برد/باخت) | اورلی تمام‌صفحه؛ برد = امتیاز نهایی (شامل پاداش مهمات باقی‌مانده) + مهمات باقی‌مانده هر نوع؛ باخت = پیام اتمام مهمات + تعداد ارک‌های زنده؛ دکمه Retry. ستاره‌ها و دکمه Next هنوز پیاده‌سازی نشده‌اند. | `[Partial]` |
```

- [ ] **Step 4: Verify badges**

- §9 remaining-shots row: `[Implemented]`
- §9 `شکست و برد`: `[Implemented]`
- §10 result-screen row: `[Partial]`
- Do not mark §9 stars, main menu, Next, or progression as implemented.

- [ ] **Step 5: Stage and commit**

```bash
git add docs/GDD.md
```

Proposed message: `docs(gdd): document win/lose rules, result overlay, and leftover bonus`

---

## Final acceptance checklist

- [ ] All enemies dead → win, regardless of remaining ammo, with final score including the last kill and unused-ammo bonus.
- [ ] All pools empty, no launched projectile alive, settle timer elapsed, enemy alive → lose.
- [ ] Last shot in flight or chain reaction within the settle window → still playing until resolved; a kill wins.
- [ ] Shared and PerCatapult ammo modes both count every pool correctly and never double-count the shared pool.
- [ ] Win overlay shows final score, bonus breakdown, and per-type remaining ammo; lose overlay shows out-of-ammo reason and surviving Orc count.
- [ ] Gameplay input is blocked/cancelled after the result; Retry reloads a clean level.
- [ ] EditMode tests pass; Play-mode QA matrix passes with a clean Console.
- [ ] `docs/GDD.md` badges match the shipped behavior.
