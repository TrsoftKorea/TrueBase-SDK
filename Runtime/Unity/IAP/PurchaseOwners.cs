using System;
using System.Collections.Generic;
using UnityEngine;

namespace TrueBase.Unity
{
    /// <summary>
    /// 이 기기에서 결제를 시작한 계정을 기억한다. 결제창을 연 뒤 확인이 끝나기 전에 계정을 바꾸면, 스토어는 그 미처리 결제를
    /// 다음에 로그인한 계정의 게임에 다시 보낸다. 시작한 계정이 따로 있는 결제는 다른 계정에 지급하지 않고 대기로 남겨,
    /// 원래 계정이 로그인했을 때 지급되게 한다. 모르는 결제(앱 재설치 뒤, 복원, 스토어에서 바로 산 것)는 지금 계정에 지급한다 —
    /// 정상 결제를 막지 않는 쪽을 고른다. 서버가 판정할 수 있는 스토어(Google Play 의 계정 표시)는 서버도 따로 거부한다.
    /// </summary>
    internal static class PurchaseOwners
    {
        private const string PrefKey = "TrueBase.IAP.PurchaseOwners";
        private const int MaxStarts = 20;
        private const int MaxOrders = 50;
        // 오래 지난 시작 기록은 버린다. 취소 신호를 놓친 기록이 남아 나중의 정상 결제를 막지 않게.
        private static readonly long StartLifeTicks = TimeSpan.FromDays(3).Ticks;

        [Serializable] private sealed class Start { public string product; public string account; public long at; }
        [Serializable] private sealed class OrderOwner { public string order; public string account; }
        [Serializable] private sealed class State { public List<Start> starts = new List<Start>(); public List<OrderOwner> orders = new List<OrderOwner>(); }

        private static State _state;

        /// <summary>결제창을 열 때.</summary>
        public static void Started(string productId, string accountId)
        {
            if (string.IsNullOrEmpty(productId) || string.IsNullOrEmpty(accountId)) return;
            var s = Load();
            s.starts.Add(new Start { product = productId, account = accountId, at = DateTime.UtcNow.Ticks });
            if (s.starts.Count > MaxStarts) s.starts.RemoveRange(0, s.starts.Count - MaxStarts);
            Save();
        }

        /// <summary>결제가 취소·실패했을 때. 그 계정이 그 상품을 연 기록 중 가장 최근 것을 지운다.</summary>
        public static void Failed(string productId, string accountId)
        {
            if (string.IsNullOrEmpty(productId) || string.IsNullOrEmpty(accountId)) return;
            var s = Load();
            var i = s.starts.FindLastIndex(x => x.product == productId && x.account == accountId);
            if (i < 0) return;
            s.starts.RemoveAt(i);
            Save();
        }

        /// <summary>
        /// 주문의 주인. 처음 보는 주문이면 그 상품의 시작 기록에서 정하고 주문 번호에 묶어 둔다 — 다시 와도 같은 답을 준다.
        /// 지금 계정이 연 기록이 있으면 지금 계정, 없으면 가장 먼저 연 다른 계정. 아무 기록도 없으면 null(모름).
        /// </summary>
        public static string OwnerOf(string orderId, string productId, string currentAccount)
        {
            var s = Load();
            if (!string.IsNullOrEmpty(orderId))
            {
                var known = s.orders.Find(x => x.order == orderId);
                if (known != null) return known.account;
            }

            var now = DateTime.UtcNow.Ticks;
            s.starts.RemoveAll(x => now - x.at > StartLifeTicks);
            var pick = s.starts.Find(x => x.product == productId && x.account == currentAccount)
                       ?? s.starts.Find(x => x.product == productId);
            if (pick == null)
            {
                Save();
                return null;
            }

            s.starts.Remove(pick);
            if (!string.IsNullOrEmpty(orderId))
            {
                s.orders.Add(new OrderOwner { order = orderId, account = pick.account });
                if (s.orders.Count > MaxOrders) s.orders.RemoveRange(0, s.orders.Count - MaxOrders);
            }
            Save();
            return pick.account;
        }

        /// <summary>지급과 결제 확정이 끝난 주문은 잊는다.</summary>
        public static void Finished(string orderId)
        {
            if (string.IsNullOrEmpty(orderId)) return;
            var s = Load();
            if (s.orders.RemoveAll(x => x.order == orderId) > 0) Save();
        }

        private static State Load()
        {
            if (_state != null) return _state;
            try { _state = JsonUtility.FromJson<State>(PlayerPrefs.GetString(PrefKey, "")); }
            catch (Exception) { _state = null; }
            _state ??= new State();
            _state.starts ??= new List<Start>();
            _state.orders ??= new List<OrderOwner>();
            return _state;
        }

        private static void Save()
        {
            PlayerPrefs.SetString(PrefKey, JsonUtility.ToJson(_state));
            PlayerPrefs.Save();
        }
    }
}
