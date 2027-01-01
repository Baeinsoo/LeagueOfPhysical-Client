using UnityEngine;

namespace LOP.UI
{
    /// <summary>라커룸 외형 카드에 쓰는, 실제 캐릭터를 찍은 그림. 만드는 것은 에디터 메뉴 "LOP/라커룸 외형 카드 그림 굽기".</summary>
    public static class LockerPartArt
    {
        public const string Folder = "LockerPartArt";

        public const string Character = "Character";
        public const string HeadShape = "HeadShape";
        public const string Face = "Face";
        public const string Hair = "Hair";
        public const string Body = "Body";

        public static string FileName(string kind, string asset) => $"{kind}_{asset}";

        /// <summary>찍어 둔 그림이 없으면 null.</summary>
        public static Texture2D Load(string fileName) => fileName == null ? null : Resources.Load<Texture2D>($"{Folder}/{fileName}");
    }
}
