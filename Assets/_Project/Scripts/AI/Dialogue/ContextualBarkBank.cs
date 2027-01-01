using UnityEngine;
using NeverBeAlone.ActionSystem;
using NeverBeAlone.Interaction;

namespace NeverBeAlone.AI.Dialogue
{
    /// <summary>
    /// Zero-latency (0ms CPU, zero GPU/LLM cost) micro-utterance bank scaled by affinity tier.
    /// Gives Anna immediate vocal/subtitle presence on single touches and physical action completions.
    /// </summary>
    public class ContextualBarkBank
    {
        private float _lastTouchBarkTime = -999f;
        private int _lastPickIndex = -1;

        private static readonly string[] HeadSwipeLow =
        {
            "Ơ... anh xoa nhẹ tay thôi nhé~",
            "Dạ, tóc em hơi rối rồi kìa anh~",
            "Ưm... anh làm em hơi ngại đó~"
        };

        private static readonly string[] HeadSwipeMid =
        {
            "Ưm~ anh xoa đầu êm quá đi~",
            "Tay anh ấm thật đấy~",
            "Em thích được anh xoa đầu thế này lắm~"
        };

        private static readonly string[] HeadSwipeHigh =
        {
            "Ưm~ cứ xoa đầu em nữa đi anh~",
            "Ở cạnh anh thế này bình yên thật đó~",
            "Hì, anh chiều em quá rồi nha~"
        };

        private static readonly string[] HeadTapLines =
        {
            "Dạ? Anh gọi em hả~?",
            "Ơi, em đang nghe anh đây~",
            "Hửm? Có chuyện gì thế anh?"
        };

        private static readonly string[] HandTouchLow =
        {
            "Ơ... anh chạm tay em ạ?",
            "Tay anh ấm ghê~"
        };

        private static readonly string[] HandTouchHigh =
        {
            "Nắm tay anh ấm thật đó~",
            "Đừng buông tay em vội nha~",
            "Hì, tay anh lớn thật đấy~"
        };

        private static readonly string[] ShoulderTouchLines =
        {
            "Ơ! Anh làm em giật mình nhẹ đó~",
            "Dạ, em quay sang với anh ngay đây~",
            "Anh khều vai em có việc gì nè?"
        };

        private static readonly string[] GiveSuccessLines =
        {
            "Của anh đây nè, anh cầm lấy nhé~",
            "Em mang tới tận tay cho anh rồi đây~",
            "Xong rồi nè, anh nhận lấy đi~"
        };

        private static readonly string[] EquipSuccessLines =
        {
            "Em đội lên rồi nè, anh thấy hợp không~?",
            "Xong rồi đó, nhìn em thế này ổn chứ anh~?"
        };

        public bool TryGetTouchBark(
            TouchZone zone,
            bool isSwipe,
            int affinity,
            float minCooldownSeconds,
            out string barkText,
            out string emotion)
        {
            barkText = string.Empty;
            emotion = AiContractConstants.EmotionNeutral;

            if (Time.unscaledTime - _lastTouchBarkTime < minCooldownSeconds)
            {
                return false;
            }

            _lastTouchBarkTime = Time.unscaledTime;

            switch (zone)
            {
                case TouchZone.Head:
                    if (isSwipe)
                    {
                        emotion = AiContractConstants.EmotionRelaxed;
                        string[] pool = affinity < 30 ? HeadSwipeLow : (affinity < 65 ? HeadSwipeMid : HeadSwipeHigh);
                        barkText = PickNonRepeating(pool);
                    }
                    else
                    {
                        emotion = AiContractConstants.EmotionHappy;
                        barkText = PickNonRepeating(HeadTapLines);
                    }
                    return true;

                case TouchZone.LeftHand:
                case TouchZone.RightHand:
                    emotion = isSwipe ? AiContractConstants.EmotionRelaxed : AiContractConstants.EmotionHappy;
                    barkText = PickNonRepeating(affinity < 45 ? HandTouchLow : HandTouchHigh);
                    return true;

                case TouchZone.LeftShoulder:
                case TouchZone.RightShoulder:
                    emotion = AiContractConstants.EmotionSurprised;
                    barkText = PickNonRepeating(ShoulderTouchLines);
                    return true;

                default:
                    return false;
            }
        }

        public bool TryGetActionOutcomeBark(
            ActionResult result,
            bool wasPlayerInitiatedChain,
            out string barkText,
            out string emotion)
        {
            barkText = string.Empty;
            emotion = AiContractConstants.EmotionNeutral;

            if (result == null || !wasPlayerInitiatedChain)
            {
                return false;
            }

            if (result.status == ActionStatus.Completed.ToString())
            {
                if (result.functionName == AiContractConstants.FnGiveToPlayer)
                {
                    emotion = AiContractConstants.EmotionHappy;
                    barkText = PickNonRepeating(GiveSuccessLines);
                    return true;
                }

                if (result.functionName == AiContractConstants.FnEquipItem)
                {
                    emotion = AiContractConstants.EmotionHappy;
                    barkText = PickNonRepeating(EquipSuccessLines);
                    return true;
                }

                return false;
            }

            if (result.status == ActionStatus.Failed.ToString())
            {
                emotion = AiContractConstants.EmotionSad;
                if (result.errorCode == "ITEM_UNAVAILABLE")
                {
                    barkText = "Món đó đang ở chỗ anh rồi nên em chưa lấy được nhé~";
                }
                else
                {
                    barkText = "Ối, em vướng chút nên chưa làm xong được, anh bảo lại em nhé~";
                }
                return true;
            }

            return false;
        }

        private string PickNonRepeating(string[] pool)
        {
            if (pool == null || pool.Length == 0)
            {
                return string.Empty;
            }

            if (pool.Length == 1)
            {
                return pool[0];
            }

            int idx = Random.Range(0, pool.Length);
            if (idx == _lastPickIndex)
            {
                idx = (idx + 1) % pool.Length;
            }

            _lastPickIndex = idx;
            return pool[idx];
        }
    }
}
