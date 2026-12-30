using System;
using System.Collections.Generic;
using DeliveryDriver.Track;
using UnityEngine;

namespace DeliveryDriver.Player
{
    /// <summary>
    /// Auto-Delivery. Sits next to the PlayerController.
    ///   - PackagePickup calls CollectPackage(): +1 carriedPackages, +score.
    ///   - DeliveryTarget (House/Porch zone) calls TryDeliver(): if carrying, -1 carriedPackages and a
    ///     pooled cube is lobbed in an arc to that porch. When it lands: house flashes, +deliveredTips.
    /// No buttons: delivering is just steering into the right lane.
    /// The arc is computed relative to the porch every frame, so it survives the spawner's origin shift.
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public class DeliveryCarrier : MonoBehaviour
    {
        [Header("Run Tally (live)")]
        public int carriedPackages;
        public int packagesCollected;
        public int deliveriesMade;
        public int missedDeliveries;
        [Tooltip("Currency earned from deliveries.")]
        public int deliveredTips;
        public int score;

        [Header("Scoring")]
        [SerializeField, Min(0)] private int pointsPerPackage = 10;
        [SerializeField, Min(0)] private int pointsPerDelivery = 50;
        [SerializeField, Min(0)] private int tipsPerDelivery = 1;
        [Tooltip("Each package of a DOUBLE (two in one spot, one house) earns this many times the normal pickup points, delivery points and tips.")]
        [SerializeField, Min(1)] private int doubleMultiplier = 2;
        [Tooltip("0 = no limit.")]
        [SerializeField, Min(0)] private int maxCarried = 0;

        [Header("Throw")]
        [SerializeField] private Material projectileMaterial;
        [Tooltip("Thrown package look (1 m long, scaled by projectileSize). Empty = a cube in projectileMaterial.")]
        [SerializeField] private GameObject projectilePrefab;
        [Tooltip("Throw start, relative to the player's feet.")]
        [SerializeField] private Vector3 throwOrigin = new Vector3(0f, 1.3f, 0.4f);
        [SerializeField, Min(0.1f)] private float throwTime = 0.45f;
        [SerializeField, Min(0f)] private float arcHeight = 2.2f;
        [SerializeField, Min(0.05f)] private float projectileSize = 0.45f;
        [SerializeField, Min(1)] private int poolSize = 6;

        [Header("Visual")]
        [Tooltip("The box the driver holds; shown only while carrying.")]
        [SerializeField] private GameObject carriedVisual;
        [Tooltip("Second box stacked on the first; shown while carrying 2 or more.")]
        [SerializeField] private GameObject carriedExtraVisual;

        public event Action PackageCollected;
        public event Action<DeliveryTarget> PackageThrown;
        public event Action<DeliveryTarget> PackageDelivered;

        private struct Flight
        {
            public Transform box;
            public DeliveryTarget target;
            public Vector3 startOffset;   // start - landing point, at launch
            public float startTime;
            public Vector3 spin;
            public int multiplier;
        }

        private PlayerController player;
        private readonly Stack<Transform> pool = new Stack<Transform>();
        private readonly List<Flight> flights = new List<Flight>();
        private Transform poolRoot;

        public int InFlight => flights.Count;
        public int DoubleMultiplier => doubleMultiplier;
        /// <summary>x Tips on every delivery that lands (Double Tip power-up). 1 = normal.</summary>
        public int TipMultiplier { get; set; } = 1;
        /// <summary>Tip Shop "Customer Charm": x Tips on every delivery (1 = nothing bought). Read at run start.</summary>
        public float UpgradeTipMultiplier { get; set; } = 1f;
        /// <summary>Tips the last landed delivery paid (for the +$X popup) and whether Double Tips was on.</summary>
        public int LastTipsAwarded { get; private set; }
        public bool LastTipDoubled { get; private set; }
        private float tipCarry;
        public int PointsPerPackage => pointsPerPackage;
        public int PointsPerDelivery => pointsPerDelivery;

        private void Awake()
        {
            player = GetComponent<PlayerController>();
            poolRoot = new GameObject("DeliveryProjectiles (pool)").transform;
            for (int i = 0; i < poolSize; i++) pool.Push(CreateProjectile());
            RefreshCarriedVisual();
        }

        private void Start() => UpgradeTipMultiplier = DeliveryDriver.Core.UpgradeManager.TipMultiplier;

        private Transform CreateProjectile()
        {
            // Pool warm-up only (and rare growth): the package model if there is one, else a plain cube.
            GameObject go;
            if (projectilePrefab != null) go = Instantiate(projectilePrefab);
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                if (projectileMaterial != null) go.GetComponent<Renderer>().sharedMaterial = projectileMaterial;
            }
            go.name = "ThrownPackage";
            foreach (var col in go.GetComponentsInChildren<Collider>(true)) Destroy(col);
            go.transform.SetParent(poolRoot, false);
            go.transform.localScale = Vector3.one * projectileSize;
            go.SetActive(false);
            return go.transform;
        }

        /// <summary>
        /// Picked up `count` packages from one spot (2 = a double, every package worth doubleMultiplier
        /// times as much). False if we can't take it (crashed, or hands full).
        /// </summary>
        public bool CollectPackage(int count = 1)
        {
            if (player.IsCrashed || count <= 0) return false;
            if (maxCarried > 0 && carriedPackages + count > maxCarried) return false;
            carriedPackages += count;
            packagesCollected += count;
            score += pointsPerPackage * count * (count > 1 ? doubleMultiplier : 1);
            RefreshCarriedVisual();
            PackageCollected?.Invoke();
            return true;
        }

        /// <summary>A delivery was missed. The order fails; score is unchanged.</summary>
        public void RecordMiss()
        {
            missedDeliveries++;
        }

        /// <summary>The package's address is behind us: it's no longer ours to deliver.</summary>
        public void DropPackage(int count = 1)
        {
            carriedPackages = Mathf.Max(0, carriedPackages - count);
            RefreshCarriedVisual();
        }

        /// <summary>Dev/testing: put packages straight into the driver's hands (no score).</summary>
        public void AddPackages(int count)
        {
            carriedPackages = Mathf.Max(0, carriedPackages + count);
            RefreshCarriedVisual();
        }

        /// <summary>Entered a porch zone. Throws a package if we have one.</summary>
        public bool TryDeliver(DeliveryTarget target)
        {
            if (player.IsCrashed || carriedPackages <= 0 || target == null) return false;
            carriedPackages--;
            RefreshCarriedVisual();

            Transform box = pool.Count > 0 ? pool.Pop() : CreateProjectile();
            Vector3 start = transform.position + throwOrigin;
            box.position = start;
            box.rotation = Quaternion.identity;
            box.gameObject.SetActive(true);
            flights.Add(new Flight
            {
                box = box,
                target = target,
                startOffset = start - target.LandingPoint,
                startTime = Time.time,
                spin = new Vector3(UnityEngine.Random.Range(-540f, 540f), UnityEngine.Random.Range(-360f, 360f), UnityEngine.Random.Range(-540f, 540f)),
                multiplier = target.PackagesWanted > 1 ? doubleMultiplier : 1,
            });
            PackageThrown?.Invoke(target);
            return true;
        }

        private void Update()
        {
            for (int i = flights.Count - 1; i >= 0; i--)
            {
                Flight f = flights[i];
                float u = (Time.time - f.startTime) / throwTime;
                bool targetGone = f.target == null || !f.target.isActiveAndEnabled;
                if (u >= 1f || targetGone)
                {
                    Land(f, !targetGone);
                    flights.RemoveAt(i);
                    continue;
                }
                Vector3 land = f.target.LandingPoint;
                f.box.position = land + f.startOffset * (1f - u) + Vector3.up * (4f * arcHeight * u * (1f - u));
                f.box.Rotate(f.spin * Time.deltaTime, Space.Self);
            }
        }

        private void Land(Flight f, bool hit)
        {
            f.box.gameObject.SetActive(false);
            pool.Push(f.box);
            if (!hit) return;
            f.target.ReceivePackage();
            deliveriesMade++;
            int tips = tipsPerDelivery * f.multiplier * Mathf.Max(1, TipMultiplier);
            if (UpgradeTipMultiplier > 1f)
            {
                // Customer Charm upgrade: fractional bonus carried over so +0.2x still adds up on 1-Tip deliveries.
                float total = tips * UpgradeTipMultiplier + tipCarry;
                int whole = Mathf.FloorToInt(total);
                tipCarry = total - whole;
                tips = whole;
            }
            deliveredTips += tips;
            LastTipsAwarded = tips;
            LastTipDoubled = TipMultiplier > 1;
            score += pointsPerDelivery * f.multiplier;
            PackageDelivered?.Invoke(f.target);
        }

        private void RefreshCarriedVisual()
        {
            if (carriedVisual != null) carriedVisual.SetActive(carriedPackages > 0);
            if (carriedExtraVisual != null) carriedExtraVisual.SetActive(carriedPackages > 1);
        }
    }
}
