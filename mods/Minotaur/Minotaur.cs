using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Minotaur
{
    public class Mod
    {
        public static Sprite Ear, Snout, Horns, Tail;

        public static void Main()
        {
            Ear = ModAPI.LoadSprite("ear.png", 2f);
            Snout = ModAPI.LoadSprite("snout.png", 2f);
            Horns = ModAPI.LoadSprite("horns.png", 2f);
            Tail = ModAPI.LoadSprite("tail.png", 2f);

            Texture2D skinSheet = ModAPI.LoadTexture("skin.png");
            Texture2D fleshSheet = ModAPI.LoadTexture("flesh.png");
            Texture2D boneSheet = ModAPI.LoadTexture("bone.png");

            ModAPI.Register(new SpawnableModification()
            {
                OriginalItem = ModAPI.FindSpawnable("Human"),
                NameOverride = "Minotaur",
                DescriptionOverride = "A heavy bull-headed fighter with knife-sharp horns. Right-click to charge.",
                CategoryOverride = ModAPI.FindCategory("Entities"),
                ThumbnailOverride = ModAPI.LoadSprite("thumbnail.png"),
                AfterSpawn = (instance) =>
                {
                    PersonBehaviour person = instance.GetComponent<PersonBehaviour>();
                    person.SetBodyTextures(skinSheet, fleshSheet, boneSheet, 2f); // HD sheets (36x158)
                    instance.transform.localScale *= 1.25f;
                    try { instance.AddComponent<MinotaurBehaviour>().Build(); }
                    catch (System.Exception e) { ModAPI.Notify("Minotaur error: " + e.Message); Debug.LogException(e); }
                }
            });
        }
    }

    public class MinotaurBehaviour : MonoBehaviour
    {
        // ---- tuning ----
        const float Bulk = 1.3f;            // body, arm and leg width
        const float Weight = 2f;            // mass multiplier
        const float Windup = 0.6f;          // seconds of head-down before the rush
        const float RushTime = 0.9f;
        const float RushSpeed = 10f;
        const float RageSpeed = 15f;
        const float Cooldown = 5f;
        const float RageCooldown = 3f;
        const float RageBelow = 0.85f;      // average health that triggers rage

        PersonBehaviour person;
        LimbBehaviour head;
        readonly List<Collider2D> added = new List<Collider2D>();
        readonly Dictionary<PersonBehaviour, float> lastStab = new Dictionary<PersonBehaviour, float>();
        readonly HashSet<PersonBehaviour> rammed = new HashSet<PersonBehaviour>();
        float windupLeft, rushLeft, readyAt, nextRefresh, side;

        public bool Rushing { get { return rushLeft > 0f; } }

        public void Build()
        {
            person = GetComponent<PersonBehaviour>();

            foreach (LimbBehaviour limb in person.Limbs)
            {
                SpriteRenderer skin = limb.GetComponent<SpriteRenderer>();
                Rigidbody2D body = limb.PhysicalBehaviour.rigidbody;
                bool isHead = limb.name == "Head";

                limb.BreakingThreshold *= 4f;
                limb.InitialHealth *= 2f;
                limb.Health = limb.InitialHealth;
                limb.ImpactDamageMultiplier *= 0.4f;
                limb.ShotDamageMultiplier *= 0.5f;
                limb.BaseStrength *= 2.5f;       // extra strength to carry the extra weight
                limb.FakeUprightForce *= Weight;

                // wider sprite and hitbox together
                if (!isHead)
                {
                    Vector3 s = limb.transform.localScale;
                    limb.transform.localScale = new Vector3(s.x * Bulk, s.y, s.z);
                }

                if (isHead)
                {
                    head = limb;
                    AddPart(limb, skin, Mod.Ear, -12, 2, 1);
                    GameObject snout = AddPart(limb, skin, Mod.Snout, 14, -6, 2);
                    GameObject horns = AddPart(limb, skin, Mod.Horns, 0, 19, 3);

                    // keep the head balanced the same after adding hitboxes
                    Vector2 centre = body.centerOfMass;
                    float inertia = body.inertia;
                    AddHitbox(snout, 14, 19, new int[] { 0,0, 11,0, 14,3, 14,11, 11,12, 0,12 });
                    PolygonCollider2D horn = AddHitbox(horns, 40, 24,
                        new int[] { 1,0, 4,6, 7,11, 11,15, 16,18, 14,23, 7,19, 3,14, 1,7 });
                    // second path: the mirrored horn
                    Vector2[] left = horn.GetPath(0);
                    Vector2[] right = new Vector2[left.Length];
                    for (int i = 0; i < left.Length; i++) right[i] = new Vector2(-left[i].x, left[i].y);
                    horn.pathCount = 2;
                    horn.SetPath(1, right);
                    body.centerOfMass = centre;
                    body.inertia = inertia;
                    horns.AddComponent<MinotaurHorn>();
                }

                if (limb.name == "LowerBody") AddPart(limb, skin, Mod.Tail, -14, -10, -1);

                limb.gameObject.AddComponent<MinotaurHit>().Setup(this);
                limb.PhysicalBehaviour.ContextMenuOptions.Buttons.Add(new ContextMenuButton(
                    "minotaur-charge",
                    "Charge",
                    "Lower the head and rush the nearest living person.",
                    new UnityAction(BeginCharge)));
            }

        }

        // runs a frame later, after the game has set up its own weights and colliders
        void Start()
        {
            if (person == null) return;
            foreach (LimbBehaviour limb in person.Limbs)
            {
                limb.PhysicalBehaviour.rigidbody.mass *= Weight;
                limb.PhysicalBehaviour.ResetColliderArray();
                limb.PhysicalBehaviour.BakeColliderGridPoints();
            }
            IgnoreOwnBody();
        }

        GameObject AddPart(LimbBehaviour limb, SpriteRenderer skin, Sprite picture, float x, float y, int order)
        {
            GameObject part = new GameObject("minotaur part");
            part.layer = limb.gameObject.layer;
            part.transform.SetParent(limb.transform, false);
            part.transform.localPosition = new Vector3(x / 70f, y / 70f, 0f);
            SpriteRenderer renderer = part.AddComponent<SpriteRenderer>();
            renderer.sprite = picture;
            renderer.sortingLayerName = skin.sortingLayerName;
            renderer.sortingOrder = skin.sortingOrder + order;
            return part;
        }

        // points are x,y pairs in picture pixels, measured from the top left
        PolygonCollider2D AddHitbox(GameObject part, int width, int height, int[] pixels)
        {
            Vector2[] points = new Vector2[pixels.Length / 2];
            for (int i = 0; i < points.Length; i++)
                points[i] = new Vector2((pixels[i * 2] - width / 2f) / 70f, (height / 2f - pixels[i * 2 + 1]) / 70f);
            PolygonCollider2D shape = part.AddComponent<PolygonCollider2D>();
            shape.pathCount = 1;
            shape.SetPath(0, points);
            added.Add(shape);
            return shape;
        }

        // stops the horns and snout bumping into his own arms and chest
        void IgnoreOwnBody()
        {
            Collider2D[] own = GetComponentsInChildren<Collider2D>();
            foreach (Collider2D extra in added)
                foreach (Collider2D other in own)
                    if (extra != null && other != null && extra != other && extra.enabled && other.enabled)
                        Physics2D.IgnoreCollision(extra, other, true);
        }

        bool CanFight()
        {
            return person != null && head != null && !head.IsDismembered
                && person.IsAlive() && person.Consciousness > 0.8f;
        }

        bool Enraged()
        {
            float total = 0f;
            foreach (LimbBehaviour limb in person.Limbs) total += limb.Health / limb.InitialHealth;
            return total / person.Limbs.Length < RageBelow;
        }

        // the button sits on every limb, so repeat clicks are ignored here
        void BeginCharge()
        {
            if (!CanFight() || Time.time < readyAt) return;

            Vector3 from = head.transform.position;
            PersonBehaviour target = null;
            float best = float.MaxValue;
            foreach (PersonBehaviour other in Object.FindObjectsOfType<PersonBehaviour>())
            {
                if (other == person || !other.IsAlive()) continue;
                float distance = Vector3.Distance(from, other.Limbs[0].transform.position);
                if (distance < best) { best = distance; target = other; }
            }
            if (target == null) return;

            side = Mathf.Sign(target.Limbs[0].transform.position.x - from.x);
            windupLeft = Windup;
            readyAt = Time.time + Windup + RushTime + (Enraged() ? RageCooldown : Cooldown);
            rammed.Clear();
            ModAPI.CreateParticleEffect("Vapor", head.transform.position + new Vector3(side * 0.3f, -0.1f, 0f)); // snort
        }

        void FixedUpdate()
        {
            if (person == null) return;
            if (Time.time >= nextRefresh) { nextRefresh = Time.time + 1f; IgnoreOwnBody(); }
            if (windupLeft <= 0f && rushLeft <= 0f) return;
            if (!CanFight()) { windupLeft = 0f; rushLeft = 0f; return; }

            if (windupLeft > 0f)
            {
                // lean in, head down
                foreach (LimbBehaviour limb in person.Limbs)
                    if (limb.name == "Head" || limb.name == "UpperBody")
                        limb.PhysicalBehaviour.rigidbody.velocity = new Vector2(side * 1.5f, -1.2f);
                windupLeft -= Time.fixedDeltaTime;
                if (windupLeft <= 0f) rushLeft = RushTime;
                return;
            }

            float speed = Enraged() ? RageSpeed : RushSpeed;
            foreach (LimbBehaviour limb in person.Limbs)
            {
                if (limb.IsDismembered) continue;
                Rigidbody2D body = limb.PhysicalBehaviour.rigidbody;
                body.velocity = new Vector2(side * speed, body.velocity.y);
            }
            rushLeft -= Time.fixedDeltaTime;
        }

        // horn = touched by the knife edge, otherwise rammed by the body mid-charge
        public void Strike(Collision2D collision, bool horn)
        {
            LimbBehaviour victim = collision.collider.GetComponentInParent<LimbBehaviour>();
            if (victim == null || victim.Person == person || victim.ImmuneToDamage) return;
            if (collision.contactCount == 0) return;

            bool ram = Rushing && !rammed.Contains(victim.Person);
            if (!ram)
            {
                if (!horn || collision.relativeVelocity.magnitude < 1.5f) return;
                float last;
                if (lastStab.TryGetValue(victim.Person, out last) && Time.time - last < 0.5f) return;
            }
            lastStab[victim.Person] = Time.time;

            Vector2 point = collision.GetContact(0).point;
            Vector2 direction = ((Vector2)victim.transform.position - (Vector2)head.transform.position).normalized;

            if (horn)
            {
                victim.CirculationBehaviour.Cut(point, direction);
                victim.CirculationBehaviour.BleedingRate += 1f;
                victim.Damage(victim.InitialHealth * (ram ? 0.5f : 0.25f));
            }

            if (ram)
            {
                rammed.Add(victim.Person);
                victim.Damage(victim.InitialHealth * 0.3f);
                if (Enraged()) victim.BreakBone();
                foreach (LimbBehaviour limb in victim.Person.Limbs)
                    limb.PhysicalBehaviour.rigidbody.velocity += new Vector2(side * 14f, 6f);
            }
        }
    }

    // sits on each limb and reports what it runs into
    public class MinotaurHit : MonoBehaviour
    {
        MinotaurBehaviour owner;

        public void Setup(MinotaurBehaviour minotaur) { owner = minotaur; }

        void OnCollisionEnter2D(Collision2D collision)
        {
            if (owner == null || collision.otherCollider == null) return;
            bool horn = collision.otherCollider.GetComponent<MinotaurHorn>() != null;
            if (horn || owner.Rushing) owner.Strike(collision, horn);
        }
    }

    // marks the horn hitbox as the sharp part
    public class MinotaurHorn : MonoBehaviour { }
}
