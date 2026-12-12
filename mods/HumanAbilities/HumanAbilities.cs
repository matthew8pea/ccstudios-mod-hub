using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

// ==========================================================
//  HUMAN ABILITIES
//  Right-click any human -> scroll to the ABILITIES section
//  (below the separator line) and toggle abilities on/off.
//
//  Invincible   - damage is allowed and healed straight back (Life Serum in the
//                 bloodstream for humans, direct heal for androids). Severed limbs stay severed.
//  Fireproof    - still catches fire, takes no damage, doesn't char
//  Always Awake - never passes out, no pain, no shock, never suffocates
//  No Gravity / Heavy
//  Knock Out / Wake / Kill / Implode / Zombify
//  No Pain / No Drowning / Suffocate / No Burning
//  Keybinds (Settings > Controls > Modded Keys): Knock Out, Wake, Kill, Revive,
//  Reanimate, Implode, Zombify - act on every selected human
//  Revive       - same as a Life Syringe: brings back the dead, then skin wounds,
//                 burns, acid and rot fade away gradually
//  Reanimate    - brings back the dead and fixes bones; skin/rot/wounds are held
//                 exactly as they are and rot stops. Not a zombie. Works on skeletons.
// ==========================================================

namespace Mod
{
    public class Mod
    {
        public static void Main()
        {
            AbilityManager.RegisterKeys();
            GameObject go = new GameObject("HumanAbilitiesManager");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<AbilityManager>();
        }
    }

    // Finds every human (including vanilla ones and loaded saves) and gives them abilities.
    // Also draws the separator line in the right-click menu.
    public class AbilityManager : MonoBehaviour
    {
        private float scanTimer = 0f;
        private ContextMenuBehaviour menu;
        private GameObject separator;

        private static readonly string[] keyIds = {
            "HumanAbilities-KO", "HumanAbilities-Wake", "HumanAbilities-Kill", "HumanAbilities-Revive",
            "HumanAbilities-Reanimate", "HumanAbilities-Implode", "HumanAbilities-Zombify" };
        private static readonly string[] keyNames = {
            "[HA] Knock Out Keybind", "[HA] Wake Keybind", "[HA] Kill Keybind", "[HA] Revive Keybind",
            "[HA] Reanimate Keybind", "[HA] Implode Keybind", "[HA] Zombify Keybind" };

        // Shows up in Settings > Controls > Modded Keys. Unbound until you pick a key.
        public static void RegisterKeys()
        {
            for (int i = 0; i < keyIds.Length; i++)
            {
                if (!InputSystem.Has(keyIds[i])) ModAPI.RegisterInput(keyNames[i], keyIds[i], KeyCode.None);
            }
        }

        private void PollKeys()
        {
            if (DialogBox.IsAnyDialogboxOpen || Global.ActiveUiBlock || TriggerEditorBehaviour.IsBeingEdited) return;
            SelectionController sel = SelectionController.Main;
            if (sel == null || sel.SelectedObjects.Count == 0) return;

            for (int k = 0; k < keyIds.Length; k++)
            {
                if (!InputSystem.Down(keyIds[k])) continue;
                foreach (PhysicalBehaviour pb in sel.SelectedObjects)
                {
                    if (pb == null) continue;
                    HumanAbilityHost host = pb.GetComponentInParent<HumanAbilityHost>();
                    if (host != null) host.RunKey(k);
                }
            }
        }

        private void Update()
        {
            PollKeys();
            scanTimer -= Time.unscaledDeltaTime;
            if (scanTimer > 0f) return;
            scanTimer = 0.4f;

            PersonBehaviour[] people = Object.FindObjectsOfType<PersonBehaviour>();
            for (int i = 0; i < people.Length; i++)
            {
                if (people[i] != null && people[i].GetComponent<HumanAbilityHost>() == null)
                {
                    people[i].gameObject.AddComponent<HumanAbilityHost>();
                }
            }
        }

        private void LateUpdate()
        {
            UpdateSeparator();
        }

        private void UpdateSeparator()
        {
            if (menu == null)
            {
                ContextMenuBehaviour[] all = Resources.FindObjectsOfTypeAll<ContextMenuBehaviour>();
                if (all.Length == 0) return;
                menu = all[0];
            }

            bool wanted = menu.gameObject.activeInHierarchy && menu.isOpen && HumanAbilityHost.AbilityButtonsShown();

            if (!wanted)
            {
                if (separator != null) Object.Destroy(separator);
                separator = null;
                return;
            }

            Transform parent = menu.ButtonParent;
            if (separator == null)
            {
                separator = Object.Instantiate(menu.Separator, parent);
                separator.name = "HumanAbilitiesSeparator";
                separator.SetActive(true);
            }

            // Sit directly above our ability buttons (they are the last buttons in the list).
            int desired = parent.childCount - 1 - HumanAbilityHost.ButtonCount;
            if (desired < 0) desired = 0;
            if (separator.transform.GetSiblingIndex() != desired)
            {
                separator.transform.SetSiblingIndex(desired);
                RectTransform rt = parent as RectTransform;
                if (rt != null) LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
            }
        }
    }

    public class HumanAbilityHost : MonoBehaviour
    {
        // ---- shared ----
        public const int ButtonCount = 16;

        // Same rates the Life Syringe uses.
        private const float BurnHealPerSecond = 0.16f;
        private const float FleshHealPerSecond = 0.8f;   // acid and rot
        private const float WoundHalfLifeRate = 1f;      // wound intensity halves every 1/rate seconds

        // true when something selected is a human with abilities (so the menu shows our buttons)
        public static bool AbilityButtonsShown()
        {
            SelectionController sel = SelectionController.Main;
            if (sel == null) return false;
            foreach (PhysicalBehaviour pb in sel.SelectedObjects)
            {
                if (pb != null && pb.GetComponentInParent<HumanAbilityHost>() != null) return true;
            }
            return false;
        }

        // ---- per human ----
        private PersonBehaviour person;
        private bool invincible, fireproof, alwaysAwake, noGravity, heavy;
        private bool noPain, noDrown, suffocate, noBurning;
        private bool serumTinted;
        private static int serumTintUsers = 0;
        private static Color serumOriginalColor;
        private Dictionary<LimbBehaviour, PhysicalProperties> origProps = new Dictionary<LimbBehaviour, PhysicalProperties>();
        private bool reviveHealing;   // after Revive: skin keeps healing gradually until clean
        private bool skinFrozen;      // after Reanimate: skin, rot and wounds are held as they were
        private Dictionary<LimbBehaviour, float> frozenRot = new Dictionary<LimbBehaviour, float>();
        private Dictionary<LimbBehaviour, float> frozenAcid = new Dictionary<LimbBehaviour, float>();
        private Dictionary<LimbBehaviour, float[]> frozenWounds = new Dictionary<LimbBehaviour, float[]>();
        private int[] lastToggleFrame = new int[16];
        private Dictionary<LimbBehaviour, float> origPassout = new Dictionary<LimbBehaviour, float>();
        private Dictionary<LimbBehaviour, float> lastHealth = new Dictionary<LimbBehaviour, float>();
        private float slowTimer = 0f;

        private void Awake()
        {
            person = GetComponent<PersonBehaviour>();
            if (person == null || person.Limbs == null) return;

            for (int i = 0; i < person.Limbs.Length; i++)
            {
                LimbBehaviour limb = person.Limbs[i];
                if (limb == null || limb.PhysicalBehaviour == null) continue;
                origPassout[limb] = limb.GForcePassoutThreshold;
                lastHealth[limb] = limb.Health;
                AddButtons(limb.PhysicalBehaviour);
            }
        }

        // ------------------------------------------------------------
        //  Right-click menu buttons (added to every limb of the human)
        // ------------------------------------------------------------
        private void AddButtons(PhysicalBehaviour pb)
        {
            if (pb.ContextMenuOptions == null || pb.ContextMenuOptions.Buttons == null) return;
            List<ContextMenuButton> list = pb.ContextMenuOptions.Buttons;

            // remove old copies of our buttons (e.g. when a human gets cloned)
            list.RemoveAll(b => b.Identity != null && b.Identity.StartsWith("ha_"));

            list.Add(new ContextMenuButton(
                "ha_invincible",
                () => "Invincible: " + (invincible ? "ON" : "OFF"),
                "Damage is healed back as fast as it happens, so it can't be killed. Severed limbs stay severed.",
                new UnityAction(() => Toggle(0, ref invincible))));

            list.Add(new ContextMenuButton(
                "ha_fireproof",
                () => "Fireproof: " + (fireproof ? "ON" : "OFF"),
                "Can still catch fire, but takes no damage from it.",
                new UnityAction(() => Toggle(1, ref fireproof))));

            list.Add(new ContextMenuButton(
                "ha_awake",
                () => "Always Awake: " + (alwaysAwake ? "ON" : "OFF"),
                "Never passes out. No pain, no shock, never suffocates.",
                new UnityAction(() => Toggle(2, ref alwaysAwake))));

            list.Add(new ContextMenuButton(
                "ha_nogravity",
                () => "No Gravity: " + (noGravity ? "ON" : "OFF"),
                "Floats instead of falling.",
                new UnityAction(() => Toggle(3, ref noGravity))));

            list.Add(new ContextMenuButton(
                "ha_heavy",
                () => "Heavy: " + (heavy ? "ON" : "OFF"),
                "Five times heavier.",
                new UnityAction(() => Toggle(4, ref heavy))));

            list.Add(new ContextMenuButton(
                "ha_revive",
                () => "Revive",
                "Like a Life Syringe: brings back the dead, then skin wounds, burns, acid and rot fade away.",
                new UnityAction(() => Revive())));

            list.Add(new ContextMenuButton(
                "ha_reanimate",
                () => "Reanimate",
                "Brings back the dead and fixes bones, but leaves skin, rot and wounds as they are (no more rotting). Works on skeletons.",
                new UnityAction(() => Reanimate())));

            list.Add(new ContextMenuButton(
                "ha_knockout",
                () => "Knock Out",
                "Passes out instantly and goes limp.",
                new UnityAction(() => KnockOut())));

            list.Add(new ContextMenuButton(
                "ha_wake",
                () => "Wake",
                "Wakes up and gets control of the body back.",
                new UnityAction(() => Wake())));

            list.Add(new ContextMenuButton(
                "ha_kill",
                () => "Kill",
                "Stops the heart and drains the blood. Turns off Invincible and Always Awake.",
                new UnityAction(() => Kill())));

            list.Add(new ContextMenuButton(
                "ha_implode",
                () => "Implode",
                "Health to zero and every joint gives way. Turns off Invincible and Always Awake.",
                new UnityAction(() => Implode())));

            list.Add(new ContextMenuButton(
                "ha_zombify",
                () => "Zombify",
                "Brings the dead back as a zombie (the game's zombie serum effect).",
                new UnityAction(() => Zombify())));

            list.Add(new ContextMenuButton(
                "ha_nopain",
                () => "No Pain: " + (noPain ? "ON" : "OFF"),
                "No pain, no shock.",
                new UnityAction(() => Toggle(12, ref noPain))));

            list.Add(new ContextMenuButton(
                "ha_nodrown",
                () => "No Drowning: " + (noDrown ? "ON" : "OFF"),
                "Never runs out of oxygen.",
                new UnityAction(() => { Toggle(13, ref noDrown); if (noDrown) suffocate = false; })));

            list.Add(new ContextMenuButton(
                "ha_suffocate",
                () => "Suffocate: " + (suffocate ? "ON" : "OFF"),
                "Oxygen stays at zero and the pain stays maxed out.",
                new UnityAction(() => { Toggle(14, ref suffocate); if (suffocate) noDrown = false; })));

            list.Add(new ContextMenuButton(
                "ha_noburning",
                () => "No Burning: " + (noBurning ? "ON" : "OFF"),
                "Can't catch fire at all.",
                new UnityAction(() => Toggle(15, ref noBurning))));
        }

        // Every limb of a human has the buttons, so selecting a whole human runs the action
        // once per limb. Only react once per human per frame.
        private void Toggle(int index, ref bool flag)
        {
            if (lastToggleFrame[index] == Time.frameCount) return;
            lastToggleFrame[index] = Time.frameCount;
            flag = !flag;
            ApplyOneShot();
        }

        // ------------------------------------------------------------
        //  Applying abilities
        // ------------------------------------------------------------
        private void ApplyOneShot()
        {
            if (person == null || person.Limbs == null) return;
            for (int i = 0; i < person.Limbs.Length; i++)
            {
                LimbBehaviour limb = person.Limbs[i];
                if (limb == null || limb.PhysicalBehaviour == null) continue;
                PhysicalBehaviour pb = limb.PhysicalBehaviour;

                if (origPassout.ContainsKey(limb))
                {
                    limb.GForcePassoutThreshold = alwaysAwake ? float.PositiveInfinity : origPassout[limb];
                }

                // No Burning: the limb can't ignite (flammability 0). Original properties come back when it's switched off.
                if (noBurning)
                {
                    if (!origProps.ContainsKey(limb) && pb.Properties != null)
                    {
                        origProps[limb] = pb.Properties;
                        PhysicalProperties clone = CloneUtil.ShallowClone<PhysicalProperties>(pb.Properties);
                        clone.Flammability = 0f;
                        pb.Properties = clone;
                    }
                }
                else if (origProps.ContainsKey(limb))
                {
                    pb.Properties = origProps[limb];
                    origProps.Remove(limb);
                }

                // Gravity + mass
                if (pb.rigidbody != null)
                {
                    pb.rigidbody.gravityScale = noGravity ? 0f : pb.InitialGravityScale;
                    pb.rigidbody.mass = heavy ? pb.InitialMass * 5f : pb.InitialMass;
                }
            }
            SetSerumTint(invincible);
        }

        // ------------------------------------------------------------
        //  Invincible: heal damage straight back with the game's Life Serum
        // ------------------------------------------------------------
        // While anybody is invincible, the Life Serum's colour is set to blood colour so the
        // injected serum doesn't tint the body. The original colour comes back afterwards.
        private void SetSerumTint(bool on)
        {
            Liquid life = Liquid.GetLiquid("LIFE SERUM");
            if (life == null) return;
            if (on && !serumTinted)
            {
                if (serumTintUsers == 0) serumOriginalColor = life.Color;
                serumTintUsers++;
                serumTinted = true;
            }
            else if (!on && serumTinted)
            {
                serumTintUsers--;
                serumTinted = false;
                if (serumTintUsers <= 0)
                {
                    serumTintUsers = 0;
                    life.Color = serumOriginalColor;
                }
            }
        }

        private void OnDestroy()
        {
            SetSerumTint(false);
        }

        // Runs every third frame. Humans: top the head up with Life Serum, which revives, heals and
        // spreads through the body. Androids can't use the serum, so they get a direct heal.
        private void InvincibleStep()
        {
            Liquid life = Liquid.GetLiquid("LIFE SERUM");
            for (int i = 0; i < person.Limbs.Length; i++)
            {
                LimbBehaviour limb = person.Limbs[i];
                if (limb == null) continue;
                CirculationBehaviour circ = limb.CirculationBehaviour;
                if (circ == null) continue;
                Liquid blood = limb.GetOriginalBloodType();

                if (limb.IsAndroid)
                {
                    limb.Health = limb.InitialHealth;
                    limb.HealBone();
                    circ.HealBleeding();
                    circ.ClearLiquid();
                    if (blood != null) circ.AddLiquid(blood, 1f);
                    circ.BloodFlow = 1f;
                    circ.IsPump = circ.WasInitiallyPumping;
                    if (limb.Person != null) limb.Person.Consciousness = 1f;
                    if (limb.PhysicalBehaviour != null) limb.PhysicalBehaviour.BurnProgress = 0f;
                }
                else if (limb.HasBrain && life != null)
                {
                    if (blood != null) life.Color = blood.Color;
                    circ.AddLiquid(life, circ.UpperLimit);
                }
            }
        }

        // Called by the keybinds (one per ability, in the order they were registered).
        public void RunKey(int index)
        {
            switch (index)
            {
                case 0: KnockOut(); break;
                case 1: Wake(); break;
                case 2: Kill(); break;
                case 3: Revive(); break;
                case 4: Reanimate(); break;
                case 5: Implode(); break;
                case 6: Zombify(); break;
            }
        }

        // ------------------------------------------------------------
        //  Life: the exact steps the game's Life Syringe / Zombie Syringe use
        // ------------------------------------------------------------
        // Heart beating again, blood flowing, limb health full, no bleeding.
        private void RestoreLife(LimbBehaviour limb, bool zombie)
        {
            limb.Health = limb.InitialHealth;
            limb.Numbness = 0f;

            CirculationBehaviour circ = limb.CirculationBehaviour;
            if (circ != null)
            {
                // top the blood back up
                Liquid blood = limb.GetOriginalBloodType();
                if (blood != null)
                {
                    float have = circ.GetAmount(blood);
                    if (!zombie || have < 0.1f) circ.AddLiquid(blood, Mathf.Max(0f, 1f - have));
                }
                circ.BloodFlow = 1f;
                circ.HealBleeding();
                circ.BleedingRate = 0f;
                circ.InternalBleedingIntensity = 0f;
                circ.IsPump = circ.WasInitiallyPumping;
                circ.GunshotWoundCount = 0;
                circ.StabWoundCount = 0;
            }

            if (limb.RoughClassification == LimbBehaviour.BodyPart.Head)
            {
                PersonBehaviour p = limb.Person;
                if (p != null)
                {
                    p.Braindead = false;
                    p.BrainDamaged = false;
                    p.BrainDamagedTime = 0f;
                    p.SeizureTime = 0f;
                    p.Consciousness = 1f;
                    p.ShockLevel = 0f;
                    p.PainLevel = 0f;
                    p.OxygenLevel = 1f;
                    p.AdrenalineLevel = 1f;
                }
            }
        }

        // Revive = Life Syringe. Life comes back at once; wounds, burns, acid and rot then fade gradually.
        private void Revive()
        {
            if (lastToggleFrame[5] == Time.frameCount) return;
            lastToggleFrame[5] = Time.frameCount;
            if (person == null || person.Limbs == null) return;

            for (int i = 0; i < person.Limbs.Length; i++)
            {
                LimbBehaviour limb = person.Limbs[i];
                if (limb == null) continue;

                limb.IsZombie = false;
                limb.HealBone();
                limb.BruiseCount = 0;
                limb.LungsPunctured = false;
                RestoreLife(limb, false);
                lastHealth[limb] = limb.Health;

                PhysicalBehaviour pb = limb.PhysicalBehaviour;
                if (pb != null)
                {
                    pb.Extinguish();
                    pb.Temperature = limb.BodyTemperature;
                }
            }
            person.BrainDamaged = false;
            person.Braindead = false;
            skinFrozen = false;
            suffocate = false;
            reviveHealing = true;
        }

        // Reanimate = alive and moving again with fixed bones. Not a zombie.
        // Skin, rot and wounds are held exactly as they were (no more rotting, no wound healing).
        private void Reanimate()
        {
            if (lastToggleFrame[6] == Time.frameCount) return;
            lastToggleFrame[6] = Time.frameCount;
            if (person == null || person.Limbs == null) return;

            reviveHealing = false;
            frozenRot.Clear();
            frozenAcid.Clear();
            frozenWounds.Clear();

            for (int i = 0; i < person.Limbs.Length; i++)
            {
                LimbBehaviour limb = person.Limbs[i];
                if (limb == null) continue;

                // remember the skin before anything else touches it
                SkinMaterialHandler skin = limb.SkinMaterialHandler;
                if (skin != null)
                {
                    frozenRot[limb] = skin.RottenProgress;
                    frozenAcid[limb] = skin.AcidProgress;
                    if (skin.damagePoints != null)
                    {
                        float[] z = new float[skin.damagePoints.Length];
                        for (int p = 0; p < z.Length; p++) z[p] = skin.damagePoints[p].z;
                        frozenWounds[limb] = z;
                    }
                }

                limb.IsZombie = false;
                limb.HealBone();
                limb.LungsPunctured = false;
                RestoreLife(limb, false);
                lastHealth[limb] = limb.Health;
            }
            skinFrozen = true;
            suffocate = false;
        }

        // Keeps a reanimated body's skin as it was: rot can't progress, wounds and acid can't heal.
        // New damage taken afterwards still shows.
        private void HoldSkin()
        {
            if (!skinFrozen || reviveHealing || invincible) return;
            if (person == null || person.Limbs == null) return;

            for (int i = 0; i < person.Limbs.Length; i++)
            {
                LimbBehaviour limb = person.Limbs[i];
                if (limb == null) continue;
                SkinMaterialHandler skin = limb.SkinMaterialHandler;
                if (skin == null) continue;

                float rot;
                if (frozenRot.TryGetValue(limb, out rot) && !Mathf.Approximately(skin.RottenProgress, rot)) skin.RottenProgress = rot;
                float acid;
                if (frozenAcid.TryGetValue(limb, out acid) && skin.AcidProgress < acid) skin.AcidProgress = acid;

                float[] z;
                if (frozenWounds.TryGetValue(limb, out z) && skin.damagePoints != null && skin.damagePoints.Length == z.Length)
                {
                    bool changed = false;
                    for (int p = 0; p < z.Length; p++)
                    {
                        if (skin.damagePoints[p].z < z[p])
                        {
                            skin.damagePoints[p].z = z[p];
                            changed = true;
                        }
                    }
                    if (changed) skin.Sync();
                }
            }
        }

        // ------------------------------------------------------------
        //  One-shot buttons: Knock Out / Wake / Kill / Implode / Zombify
        // ------------------------------------------------------------
        private bool Once(int index)
        {
            if (lastToggleFrame[index] == Time.frameCount) return false;
            lastToggleFrame[index] = Time.frameCount;
            return person != null && person.Limbs != null;
        }

        private void KnockOut()
        {
            if (!Once(7)) return;
            alwaysAwake = false;
            ApplyOneShot();
            person.Consciousness = 0f;
            for (int i = 0; i < person.Limbs.Length; i++)
            {
                if (person.Limbs[i] != null) person.Limbs[i].Numbness = 1f;
            }
        }

        private void Wake()
        {
            if (!Once(8)) return;
            person.Consciousness = 1f;
            person.PainLevel = 0f;
            person.ShockLevel = 0f;
            for (int i = 0; i < person.Limbs.Length; i++)
            {
                if (person.Limbs[i] != null) person.Limbs[i].Numbness = 0f;
            }
        }

        // Kill / Implode switch off the abilities that would undo them.
        private void StripProtection()
        {
            invincible = false;
            alwaysAwake = false;
            suffocate = false;
            skinFrozen = false;
            reviveHealing = false;
            ApplyOneShot();
        }

        private void Kill()
        {
            if (!Once(9)) return;
            StripProtection();
            for (int i = 0; i < person.Limbs.Length; i++)
            {
                LimbBehaviour limb = person.Limbs[i];
                if (limb == null || limb.CirculationBehaviour == null) continue;
                limb.CirculationBehaviour.IsPump = false;
                limb.CirculationBehaviour.ForceSetAllLiquid(0f);
            }
        }

        private void Implode()
        {
            if (!Once(10)) return;
            StripProtection();
            for (int i = 0; i < person.Limbs.Length; i++)
            {
                LimbBehaviour limb = person.Limbs[i];
                if (limb == null) continue;
                limb.Health = 0f;
                if (limb.CirculationBehaviour != null) limb.CirculationBehaviour.IsPump = false;
                limb.BreakingThreshold = 0f;
                lastHealth[limb] = 0f;
            }
        }

        // Zombify = the game's zombie serum effect: alive again, zombie flag on, skin untouched.
        private void Zombify()
        {
            if (!Once(11)) return;
            reviveHealing = false;
            suffocate = false;
            for (int i = 0; i < person.Limbs.Length; i++)
            {
                LimbBehaviour limb = person.Limbs[i];
                if (limb == null) continue;
                if (limb.SpeciesIdentity == "Android") continue;
                limb.IsZombie = true;
                RestoreLife(limb, true);
                lastHealth[limb] = limb.Health;
            }
        }

        // ------------------------------------------------------------
        //  Gradual skin healing (same rates as the Life Syringe)
        // ------------------------------------------------------------
        // Returns true while there is still something left to heal on this limb.
        private bool HealStep(LimbBehaviour limb, float dt, bool includeRot)
        {
            bool busy = false;

            PhysicalBehaviour pb = limb.PhysicalBehaviour;
            if (pb != null && pb.BurnProgress > 0f)
            {
                float burn = pb.BurnProgress - dt * BurnHealPerSecond;
                pb.BurnProgress = burn <= 0.1f ? 0f : burn;
                if (pb.BurnProgress > 0f) busy = true;
            }

            SkinMaterialHandler skin = limb.SkinMaterialHandler;
            if (skin == null) return busy;

            if (skin.AcidProgress > 0f)
            {
                float acid = skin.AcidProgress - dt * FleshHealPerSecond;
                skin.AcidProgress = acid <= 0.1f ? 0f : acid;
                if (skin.AcidProgress > 0f) busy = true;
            }

            if (includeRot && skin.RottenProgress > 0f)
            {
                float rot = skin.RottenProgress - dt * FleshHealPerSecond;
                skin.RottenProgress = rot <= 0.1f ? 0f : rot;
                if (skin.RottenProgress > 0f) busy = true;
            }

            Vector4[] points = skin.damagePoints;
            if (points != null)
            {
                float factor = Mathf.Pow(0.5f, dt * WoundHalfLifeRate);
                bool changed = false;
                for (int p = 0; p < points.Length; p++)
                {
                    if (points[p].z <= 0f) continue;
                    points[p].z *= factor;
                    if (points[p].z < 0.01f) points[p].z = 0f;
                    else busy = true;
                    changed = true;
                }
                if (changed) skin.Sync();
            }
            return busy;
        }

        // Fire wounds on the skin (used by Fireproof so burning leaves no marks).
        private void ClearBurnWounds(LimbBehaviour limb)
        {
            SkinMaterialHandler skin = limb.SkinMaterialHandler;
            if (skin == null || skin.damagePoints == null) return;
            Vector4[] points = skin.damagePoints;
            bool changed = false;
            for (int p = 0; p < points.Length; p++)
            {
                if (points[p].z > 0f && Mathf.RoundToInt(points[p].w) == (int)DamageType.Burn)
                {
                    points[p].z = 0f;
                    changed = true;
                }
            }
            if (changed) skin.Sync();
        }

        // ------------------------------------------------------------
        //  Continuous protection (Invincible / Fireproof / Always Awake)
        // ------------------------------------------------------------
        private void Protect(bool tick)
        {
            if (person == null || person.Limbs == null) return;
            if (!fireproof && !alwaysAwake && !noPain && !noDrown && !suffocate && !noBurning) return;

            bool anyHot = false;
            for (int i = 0; i < person.Limbs.Length; i++)
            {
                LimbBehaviour limb = person.Limbs[i];
                if (limb == null) continue;
                PhysicalBehaviour pb = limb.PhysicalBehaviour;

                if (noBurning && pb != null)
                {
                    if (pb.OnFire) pb.Extinguish();
                    pb.BurnProgress = 0f;
                    limb.InternalTemperature = limb.BodyTemperature;
                }

                if (fireproof && pb != null)
                {
                    // Fire is allowed to burn. While a limb is burning or hot, it takes no damage:
                    // health is held, the core stays cool (no heat pain), the skin doesn't char.
                    bool hot = pb.OnFire || pb.Temperature > limb.BodyTemperature + 30f;
                    float last;
                    if (!lastHealth.TryGetValue(limb, out last)) last = limb.Health;

                    if (hot)
                    {
                        anyHot = true;
                        if (limb.Health < last) limb.Health = last;
                        else lastHealth[limb] = limb.Health;
                        limb.InternalTemperature = limb.BodyTemperature;
                        pb.BurnProgress = 0f;
                        if (tick) ClearBurnWounds(limb);
                    }
                    else
                    {
                        lastHealth[limb] = limb.Health;
                    }
                }
            }

            if (alwaysAwake)
            {
                person.Braindead = false;
                person.BrainDamaged = false;
                person.BrainDamagedTime = 0f;
                person.SeizureTime = 0f;
                person.OxygenLevel = 1f;
            }
            if (alwaysAwake) person.Consciousness = 1f;
            if (alwaysAwake || noPain || (fireproof && anyHot))
            {
                person.PainLevel = 0f;
                person.ShockLevel = 0f;
            }
            if (noDrown) person.OxygenLevel = 1f;
            if (suffocate)
            {
                person.OxygenLevel = 0f;
                person.PainLevel = 1f;
            }
        }

        // Gradual skin healing after Revive (wounds, burns, acid and rot).
        private void HealOverTime()
        {
            if (person == null || person.Limbs == null) return;
            if (!reviveHealing) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            bool busy = false;
            for (int i = 0; i < person.Limbs.Length; i++)
            {
                LimbBehaviour limb = person.Limbs[i];
                if (limb == null) continue;
                if (HealStep(limb, dt, reviveHealing)) busy = true;
            }

            if (reviveHealing && !busy)
            {
                reviveHealing = false;
                // tidy up: wipes whatever tiny traces are left
                for (int i = 0; i < person.Limbs.Length; i++)
                {
                    LimbBehaviour limb = person.Limbs[i];
                    if (limb != null && limb.SkinMaterialHandler != null) limb.SkinMaterialHandler.ClearAllDamage();
                }
            }
        }

        private void Update()
        {
            Protect(false);
            if (invincible && person != null && person.Limbs != null && Time.frameCount % 3 == 0) InvincibleStep();
            HealOverTime();
            HoldSkin();
        }

        private void FixedUpdate()
        {
            slowTimer -= Time.fixedDeltaTime;
            bool tick = slowTimer <= 0f;
            if (tick) slowTimer = 0.1f;
            Protect(tick);
        }

        private void LateUpdate()
        {
            Protect(false);
            HoldSkin();
        }
    }
}
