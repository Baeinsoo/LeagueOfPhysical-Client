using UnityEngine;

namespace LOP
{
    /// <summary>"핑 표시" 설정을 기기에 기억한다. 켜면 오른쪽 위에 핑 숫자가 늘 보인다(기본 끔). 설정 셸이 쓰고 연결 표시가 매 프레임 읽는다.</summary>
    public static class NetworkDisplayPrefs
    {
        public const string ShowPingKey = "lop.net.showPing";

        public static bool ShowPing => PlayerPrefs.GetInt(ShowPingKey, 0) != 0;

        public static void SetShowPing(bool show) => PlayerPrefs.SetInt(ShowPingKey, show ? 1 : 0);
    }
}
