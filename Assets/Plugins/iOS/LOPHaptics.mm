// iOS 진동. 애플의 짧은 "톡"(Taptic Engine)을 부른다 — Handheld.Vibrate는 0.4초 남짓 길게 울려 쓰지 않는다.
// 종류 번호는 C# HapticPulse와 같다: 1 = 가볍게, 2 = 조금 세게, 3 = 짧게 두 번.
#import <UIKit/UIKit.h>

static void LOPImpact(UIImpactFeedbackStyle style)
{
    UIImpactFeedbackGenerator *generator = [[UIImpactFeedbackGenerator alloc] initWithStyle:style];
    [generator prepare];
    [generator impactOccurred];
}

extern "C" void LOPHaptics_Play(int pulse)
{
    dispatch_async(dispatch_get_main_queue(), ^{
        switch (pulse)
        {
            case 1:
                LOPImpact(UIImpactFeedbackStyleLight);
                break;
            case 2:
                LOPImpact(UIImpactFeedbackStyleMedium);
                break;
            case 3:
                // 사이 쉼이 짧으면 한 번으로 뭉개진다 — 안드로이드와 같이 0.1초 뒤 한 번 더.
                LOPImpact(UIImpactFeedbackStyleHeavy);
                dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(0.1 * NSEC_PER_SEC)), dispatch_get_main_queue(), ^{
                    LOPImpact(UIImpactFeedbackStyleHeavy);
                });
                break;
            default:
                break;
        }
    });
}
