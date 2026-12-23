using System;
using System.Collections.Generic;
using UnityEngine;

namespace TrueBase.Unity
{
    /// <summary>
    /// 이 기기에서 결제를 시작한 계정을 기억한다. 결제창을 연 뒤 확인이 끝나기 전에 계정을 바꾸면, 스토어는 그 미처리 결제를
    /// 다음에 로그인한 계정의 게임에 다시 보낸다. 시작한 계정이 따로 있는 결제는 다른 계정에 지급하지 않고 대기로 남겨,
    /// 원래 계정이 로그인했을 때 지급되게 한다. 모르는 결제(앱 재설치 뒤, 스토어에서 바로 산 것)는 지금 계정에 지급한다 —
    /// 정상 결제를 막지 않는 쪽을 고른다. 서버가 판정할 수 있는 스토어(Google Play 의 계정 표시)는 서버도 따로 거부한다.
    /// 근거가 있어 정한 주인은 주문 번호에 묶는다 — 대기로 남았다 다시 와도 같은 답을 준다. 근거 없이 지금 계정으로 본 주문은
    /// 묶지 않는다 — 묶으면 진짜 주인이 나중에 로그인해도 기기가 막는다. 같은 까닭으로 서버가 다른 계정 것이라 하면 묶음을 푼다.
    /// 한계: 계정 표시가 없는 스토어(App Store)에서 두 계정이 같은 상품을 동시에 연 채 두 결제가 함께 남으면 서로 바뀔 수 있다.
    /// </summary>
    internal static class PurchaseOwners
    {
        private const string PrefKey = "TrueBase.IAP.PurchaseOwners";
        private const int MaxStarts = 20;
        private const int MaxOrders = 50;
        // 오래 지난 시작 기록은 버린다. 취소 신호를 놓친 기록이 남아 나중의 정상 결제를 막지 않게.
        private static readonly long StartLifeTicks = TimeSpan.FromDays(3).Ticks;
        // 묶어 둔 주문도 기한이 지나면 잊는다. 시작한 계정이 다시 오지 않는 결제가 이 기기에서 영영 막히지 않게 — 그 뒤에는 지금 계정 몫이다.
        private static readonly long OrderLifeTicks = TimeSpan.FromDays(30).Ticks;

        [Serializable] private sealed class Start { public string product; public string account; public long at; }
        [Serializable] private sealed class OrderOwner { public string order; public string account; public long at; }
        [Serializable] private sealed class State { public List<Start> starts = new List<Start>(); public List<OrderOwner> orders = new List<OrderOwner>(); }

        private static State _state;

        /// <summary>결제창을 열 때.</summary>
        public static void Started(string productId, string accountId)
        {
            if (string.IsNullOrEmpty(productId) || string.IsNullOrEmpty(accountId)) return;
            Guard(() =>
            {
                var s = Load();
                s.starts.Add(new Start { product = productId, account = accountId, at = DateTime.UtcNow.Ticks });
                if (s.starts.Count > MaxStarts) s.starts.RemoveRange(0, s.starts.Count - MaxStarts);
                Save();
            });
        }

        /// <summary>결제가 취소·실패했을 때. 그 계정이 그 상품을 연 기록 중 가장 최근 것을 지운다.</summary>
        public static void Failed(string productId, string accountId)
        {
            if (string.IsNullOrEmpty(productId) || string.IsNullOrEmpty(accountId)) return;
            Guard(() =>
            {
                var s = Load();
                var i = s.starts.FindLastIndex(x => x.product == productId && x.account == accountId);
                if (i < 0) return;
                s.starts.RemoveAt(i);
                Save();
            });
        }

        /// <summary>
        /// 주문의 주인. 이미 묶어 둔 주문이면 그 계정. 처음 보는 주문이면 스토어의 계정 표시 → 지금 계정이 연 기록 →
        /// 가장 먼저 연 다른 계정의 기록 순으로 정해 주문 번호에 묶는다. 아무 근거도 없으면 묶지 않고 지금 계정을 돌려준다.
        /// </summary>
        /// <param name="storeAccount">스토어가 주문에 붙여 준 계정 표시. 없으면 null.</param>
        public static string OwnerOf(string orderId, string productId, string currentAccount, string storeAccount)
        {
            string owner = currentAccount;
            Guard(() => owner = OwnerOfCore(orderId, productId, currentAccount, storeAccount));
            return owner;
        }

        private static string OwnerOfCore(string orderId, string productId, string currentAccount, string storeAccount)
        {
            var s = Load();
            var now = DateTime.UtcNow.Ticks;
            // 시계를 되돌려도 기록이 영영 남지 않게 차이의 크기로 본다.
            s.starts.RemoveAll(x => Math.Abs(now - x.at) > StartLifeTicks);
            s.orders.RemoveAll(x => Math.Abs(now - x.at) > OrderLifeTicks);

            if (!string.IsNullOrEmpty(orderId))
            {
                var known = s.orders.Find(x => x.order == orderId);
                if (known != null)
                {
                    Save();
                    return known.account;
                }
            }

            string owner;
            if (!string.IsNullOrEmpty(storeAccount))
            {
                owner = storeAccount;
                var i = s.starts.FindIndex(x => x.product == productId && x.account == owner);
                if (i >= 0) s.starts.RemoveAt(i);
            }
            else
            {
                var pick = s.starts.Find(x => x.product == productId && x.account == currentAccount)
                           ?? s.starts.Find(x => x.product == productId);
                if (pick == null)
                {
                    Save();
                    return currentAccount;
                }
                s.starts.Remove(pick);
                owner = pick.account;
            }

            if (!string.IsNullOrEmpty(orderId))
            {
                s.orders.Add(new OrderOwner { order = orderId, account = owner, at = now });
                if (s.orders.Count > MaxOrders) s.orders.RemoveRange(0, s.orders.Count - MaxOrders);
            }
            Save();
            return owner;
        }

        /// <summary>주문의 묶음을 지운다. 지급과 확정이 끝났거나, 서버가 다른 계정의 결제라고 했을 때.</summary>
        public static void Forget(string orderId)
        {
            if (string.IsNullOrEmpty(orderId)) return;
            Guard(() =>
            {
                var s = Load();
                if (s.orders.RemoveAll(x => x.order == orderId) > 0) Save();
            });
        }

        // 기기 저장소 오류가 결제 처리 흐름(끝 알림 한 번)을 끊지 않게 한다. 기록을 못 쓰면 판정만 약해진다.
        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { Debug.LogWarning($"[Supabase.IAP] 결제 계정 기록을 읽거나 쓰지 못했습니다: {e.Message}"); }
        }

        private static State Load()
        {
            if (_state != null) return _state;
            try { _state = JsonUtility.FromJson<State>(PlayerPrefs.GetString(PrefKey, "")); }
            catch (Exception) { _state = null; }
            _state ??= new State();
            _state.starts ??= new List<Start>();
            _state.orders ??= new List<OrderOwner>();
            // 시각 없이 묶인 주문(0.13.1 기록)은 지금부터 기한을 센다.
            var now = DateTime.UtcNow.Ticks;
            foreach (var o in _state.orders) if (o.at == 0) o.at = now;
            return _state;
        }

        private static void Save()
        {
            PlayerPrefs.SetString(PrefKey, JsonUtility.ToJson(_state));
            PlayerPrefs.Save();
        }
    }
}
