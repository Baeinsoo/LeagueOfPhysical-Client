using System;

namespace LOP.UI
{
    public enum SkydiveNoticeKind { None, Saved, CatchNear, Respawned }

    public readonly struct SkydiveNotice
    {
        public readonly SkydiveNoticeKind Kind;
        public readonly string Text;

        public SkydiveNotice(SkydiveNoticeKind kind, string text)
        {
            Kind = kind;
            Text = text;
        }
    }

    /// <summary>
    /// 스카이다이브 배너에 띄울 알림을 정한다. 값이 "바뀐 순간"에만 알림을 내므로 직전 값을 기억한다.
    /// </summary>
    public class SkydiveNotices
    {
        private bool saveSeen;
        private int lastSavePad;
        private bool lastNear;

        public SkydiveNotice? ObserveSave(int serverPadId, bool received, Func<int, string> label)
        {
            if (!received)
            {
                return null;
            }
            // 처음 받은 값은 기준일 뿐이다 — 들어오자마자 "저장됨"이 뜨면 안 된다.
            if (!saveSeen)
            {
                saveSeen = true;
                lastSavePad = serverPadId;
                return null;
            }
            if (serverPadId == lastSavePad)
            {
                return null;
            }
            lastSavePad = serverPadId;
            if (serverPadId == SkydiveSave.None)
            {
                return null;
            }
            string name = label?.Invoke(serverPadId);
            string text = string.IsNullOrEmpty(name) ? "💾 저장됨" : $"💾 저장됨 — {name}";
            return new SkydiveNotice(SkydiveNoticeKind.Saved, text);
        }

        public SkydiveNotice? ObserveCatch(bool near)
        {
            bool entered = near && !lastNear;
            lastNear = near;
            return entered ? new SkydiveNotice(SkydiveNoticeKind.CatchNear, "★ 정령에 닿으면 끝!") : null;
        }

        public SkydiveNotice Respawned(SkydiveRespawnCause cause)
        {
            string text = cause switch
            {
                SkydiveRespawnCause.Laser => "레이저! 저장 지점으로",
                SkydiveRespawnCause.Landing => "착지 실패! 저장 지점으로",
                SkydiveRespawnCause.Door => "문에 끼었다! 저장 지점으로",
                SkydiveRespawnCause.Retry => "다시 떨어지기!",
                _ => "저장 지점으로",
            };
            return new SkydiveNotice(SkydiveNoticeKind.Respawned, text);
        }
    }
}
