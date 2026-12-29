using System.Runtime.InteropServices;

namespace LOP
{
    /// <summary>
    /// iOS 진동. 애플의 짧은 진동기(<c>UIImpactFeedbackGenerator</c>)를 <c>Plugins/iOS/LOPHaptics.mm</c>로 부른다.
    /// 무음 모드나 "시스템 햅틱" 끔이면 iOS가 알아서 울리지 않는다.
    /// </summary>
    public sealed class IOSHaptics : IHaptics
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void LOPHaptics_Play(int pulse);
#endif

        public void Play(HapticPulse pulse)
        {
            int code = NativeCode(pulse);
            if (code == 0)
            {
                return;
            }
#if UNITY_IOS && !UNITY_EDITOR
            LOPHaptics_Play(code);
#endif
        }

        /// <summary>네이티브 쪽(LOPHaptics.mm)이 받는 번호. 0이면 부르지 않는다.</summary>
        public static int NativeCode(HapticPulse pulse)
        {
            switch (pulse)
            {
                case HapticPulse.Light: return 1;
                case HapticPulse.Medium: return 2;
                case HapticPulse.DoubleTap: return 3;
                case HapticPulse.Heavy: return 4;
                default: return 0;
            }
        }
    }
}
