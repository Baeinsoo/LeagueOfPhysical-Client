using UnityEditor;

namespace LOP.EditorTools
{
    /// <summary>로컬 검증 전용: 다음에 받는 매치의 맵을 바꾼다(RoomDataStore가 에디터에서만 읽는다).</summary>
    public static class ForceMapMenu
    {
        private const string Key = "LOP.Debug.ForceMapId";

        [MenuItem("LOP/Debug/다음 매치 맵 강제/투석기 사냥(13)")]
        public static void Catapult() => EditorPrefs.SetInt(Key, 13);

        [MenuItem("LOP/Debug/다음 매치 맵 강제/벽 허물기(24)")]
        public static void BrickWall()
        {
            EditorPrefs.SetInt(Key, 24);
            UnityEngine.Debug.LogWarning("[Debug] 클라 맵만 24로 바뀐다. 서버 픽스처(ConfigureRoomComponent)도 mapId 24·gameModeId 14여야 한다 — 아니면 벽 허물기 상태가 안 온다");
        }

        [MenuItem("LOP/Debug/다음 매치 맵 강제/손바닥 수련(27)")]
        public static void Palm()
        {
            EditorPrefs.SetInt(Key, 27);
            UnityEngine.Debug.LogWarning("[Debug] 클라 맵만 27로 바뀐다. 서버 픽스처(ConfigureRoomComponent)도 mapId 27·gameModeId 14여야 한다 — 아니면 손바닥 수련 상태가 안 온다");
        }

        [MenuItem("LOP/Debug/다음 매치 맵 강제/끄기")]
        public static void Off() => EditorPrefs.DeleteKey(Key);
    }
}
