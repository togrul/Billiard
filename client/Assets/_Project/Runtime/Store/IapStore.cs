using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Purchasing;

namespace Kiy
{
    /// <summary>
    /// Real money through Google Play Billing and StoreKit 2 (Unity IAP 5). A purchase stays pending until the
    /// server has checked the receipt with the store and credited the gold; only then is it confirmed
    /// (consumed / finished). If the app dies in between, the store hands the order back on the next start
    /// (FetchPurchases after the products arrive routes unfinished orders to OnPurchasePending again).
    /// Receipts: Google → {packageName, productId, purchaseToken}; Apple → the StoreKit 2 signed transaction (JWS),
    /// or the transaction id when no JWS is available (the server then looks it up); Unity's fake store in the
    /// Editor → "fake:&lt;transaction id&gt;" for the server's fake verifier.
    /// </summary>
    public sealed class IapStore
    {
        [Serializable] sealed class Unified { public string Store, TransactionID, Payload; }
        [Serializable] sealed class GooglePayload { public string json; }
        [Serializable] sealed class GooglePurchase { public string packageName, productId, purchaseToken; }

        public delegate void Verify(string store, string product, string receipt);

        readonly Verify _verify;
        readonly List<ProductDefinition> _definitions;
        readonly Dictionary<string, PendingOrder> _pending = new Dictionary<string, PendingOrder>();   // receipt → order
        readonly StoreController _controller;
        bool _ready;

        public IapStore(GoldPackEntry[] packs, Verify verify)
        {
            _verify = verify;
            _definitions = packs.Select(p => new ProductDefinition(p.product, ProductType.Consumable)).ToList();
            // real-money bundles (the starter club): once per account, so non-consumable at the store too
            foreach (BundleEntry b in Catalog.Bundles)
                if (!string.IsNullOrEmpty(b.product)) _definitions.Add(new ProductDefinition(b.product, ProductType.NonConsumable));
            // VIP: an auto-renewable subscription (Google Play Billing subscription / StoreKit 2); the server owns the entitlement
            if (Catalog.Vip != null) _definitions.Add(new ProductDefinition(Catalog.Vip.product, ProductType.Subscription));
            _controller = UnityIAPServices.StoreController();
            _controller.OnStoreConnected += () => _controller.FetchProducts(_definitions);
            _controller.OnStoreDisconnected += d => { _ready = false; Debug.LogWarning("[KIY] IAP store disconnected: " + d.message); };
            _controller.OnProductsFetched += OnProductsFetched;
            _controller.OnProductsFetchFailed += f => Debug.LogWarning("[KIY] IAP products fetch failed: " + f.FailureReason);
            _controller.OnPurchasesFetched += OnPurchasesFetched;
            _controller.OnPurchasesFetchFailed += f => Debug.LogWarning("[KIY] IAP purchases fetch failed: " + f.message);
            _controller.OnPurchasePending += OnPurchasePending;
            _controller.OnPurchaseConfirmed += OnPurchaseConfirmed;
            _controller.OnPurchaseFailed += o => Debug.Log("[KIY] IAP " + ProductId(o) + " failed: " + o.FailureReason + " " + o.Details);
            _controller.OnPurchaseDeferred += o => Debug.Log("[KIY] IAP " + ProductId(o) + " deferred (waiting for approval)");
            Connect();
        }

        async void Connect()
        {
            try { await _controller.Connect(); }
            catch (Exception e) { Debug.LogWarning("[KIY] IAP connect failed: " + e.Message); }
        }

        public bool Ready { get { return _ready; } }

        /// <summary>The store's own price in the player's currency, or null before the store answered.</summary>
        public string Price(string product)
        {
            Product p = _ready ? _controller.GetProductById(product) : null;
            return p != null && p.availableToPurchase ? p.metadata.localizedPriceString : null;
        }

        public bool Buy(string product)
        {
            if (!_ready) return false;
            Product p = _controller.GetProductById(product);
            if (p == null) return false;
            _controller.PurchaseProduct(p);
            return true;
        }

        /// <summary>The server granted (or permanently refused) this receipt: let the store finish the transaction.</summary>
        public void Finish(string receipt)
        {
            PendingOrder order;
            if (receipt != null && _pending.TryGetValue(receipt, out order))
            {
                _pending.Remove(receipt);
                _controller.ConfirmPurchase(order);
            }
        }

        /// <summary>
        /// Asks the store again for unfinished purchases (on iOS this also syncs with the App Store, which may ask
        /// the player to sign in); each one comes back through the normal verify → Finish path.
        /// </summary>
        public void Restore()
        {
            if (!_ready) return;
            _controller.RestoreTransactions((ok, error) => { if (!ok) Debug.Log("[KIY] IAP restore failed: " + error); });
        }

        void OnProductsFetched(List<Product> products)
        {
            _ready = true;
            // Orders left pending by an earlier run (the app died before the server answered) are routed to OnPurchasePending.
            _controller.FetchPurchases();
        }

        /// <summary>
        /// A subscription the store already finished (bought on another device, restored, or renewed while the app was closed)
        /// goes to the server again: the server owns the VIP entitlement and its expiry. Nothing is left to finish.
        /// </summary>
        void OnPurchasesFetched(Orders orders)
        {
            if (orders == null || orders.ConfirmedOrders == null || Catalog.Vip == null) return;
            foreach (ConfirmedOrder order in orders.ConfirmedOrders)
            {
                string product = ProductId(order);
                if (product != Catalog.Vip.product) continue;
                string store, receipt;
                Receipt(order, product, out store, out receipt);
                if (!string.IsNullOrEmpty(receipt)) _verify(store, product, receipt);
            }
        }

        void OnPurchasePending(PendingOrder order)
        {
            string product = ProductId(order);
            string store, receipt;
            Receipt(order, product, out store, out receipt);
            if (string.IsNullOrEmpty(product) || string.IsNullOrEmpty(receipt))
            {
                Debug.LogWarning("[KIY] IAP pending order without product or receipt; left pending");
                return;
            }
            _pending[receipt] = order;
            _verify(store, product, receipt);
        }

        /// <summary>The store's name for the server and the receipt it checks (see the class summary).</summary>
        static void Receipt(Order order, string product, out string store, out string receipt)
        {
            if (order.StoreName == GooglePlay.Name || (order.StoreName == null && Application.platform == RuntimePlatform.Android))
            {
                store = "google";
                receipt = GoogleReceipt(order, product);
            }
            else if (order.StoreName == "fake")   // FakeAppStore.Name (internal in IAP 5)
            {
                store = "fake";
                receipt = "fake:" + order.Info.TransactionID;
            }
            else
            {
                store = "apple";
                string jws = order.Info.Apple != null ? order.Info.Apple.jwsRepresentation : null;
                receipt = !string.IsNullOrEmpty(jws) ? jws : order.Info.TransactionID;
            }
        }

        static void OnPurchaseConfirmed(Order order)
        {
            var failed = order as FailedOrder;
            if (failed != null) Debug.LogWarning("[KIY] IAP confirm of " + ProductId(order) + " failed: " + failed.FailureReason + " " + failed.Details);
        }

        /// <summary>{packageName, productId, purchaseToken} from the Play purchase JSON inside Unity's unified receipt.</summary>
        static string GoogleReceipt(Order order, string product)
        {
            GooglePurchase data = null;
            try
            {
                Unified unified = JsonUtility.FromJson<Unified>(order.Info.Receipt);
                GooglePayload payload = unified != null && !string.IsNullOrEmpty(unified.Payload) ? JsonUtility.FromJson<GooglePayload>(unified.Payload) : null;
                if (payload != null && !string.IsNullOrEmpty(payload.json)) data = JsonUtility.FromJson<GooglePurchase>(payload.json);
            }
            catch (ArgumentException e) { Debug.LogWarning("[KIY] IAP unreadable Google receipt: " + e.Message); }
            var r = new GooglePurchase
            {
                packageName = data != null && !string.IsNullOrEmpty(data.packageName) ? data.packageName : Application.identifier,
                productId = data != null && !string.IsNullOrEmpty(data.productId) ? data.productId : product,
                // IAP 5 uses the purchase token as the transaction id on Google Play
                purchaseToken = data != null && !string.IsNullOrEmpty(data.purchaseToken) ? data.purchaseToken : order.Info.TransactionID,
            };
            return string.IsNullOrEmpty(r.purchaseToken) ? null : JsonUtility.ToJson(r);
        }

        static string ProductId(Order order)
        {
            CartItem item = order != null && order.CartOrdered != null ? order.CartOrdered.Items().FirstOrDefault() : null;
            return item != null && item.Product != null && item.Product.definition != null ? item.Product.definition.id : null;
        }
    }
}
