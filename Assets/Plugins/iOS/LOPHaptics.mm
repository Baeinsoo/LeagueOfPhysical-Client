// iOS 진동. 애플의 짧은 "톡"(Taptic Engine)을 부른다 — Handheld.Vibrate는 0.4초 남짓 길게 울려 쓰지 않는다.
// 종류 번호는 C# HapticPulse와 같다: 1 = 가볍게, 2 = 조금 세게, 3 = 짧게 두 번, 4 = 묵직하게 한 번.
// 유니티 스크립트는 이미 메인 스레드에서 부르므로 바로 울린다(한 번 더 넘기면 한 프레임 늦는다).
// 진동기는 종류마다 하나를 살려 두고 울린 뒤 다시 준비시켜, 다음 진동 때 기계를 깨우는 지연이 없게 한다.
#import <UIKit/UIKit.h>

static UIImpactFeedbackGenerator *Light;
static UIImpactFeedbackGenerator *Medium;
static UIImpactFeedbackGenerator *Heavy;

static UIImpactFeedbackGenerator *LOPGenerator(UIImpactFeedbackStyle style)
{
    switch (style)
    {
        case UIImpactFeedbackStyleLight:
            if (Light == nil) Light = [[UIImpactFeedbackGenerator alloc] initWithStyle:style];
            return Light;
        case UIImpactFeedbackStyleMedium:
            if (Medium == nil) Medium = [[UIImpactFeedbackGenerator alloc] initWithStyle:style];
            return Medium;
        default:
            if (Heavy == nil) Heavy = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleHeavy];
            return Heavy;
    }
}

static void LOPImpactWith(UIImpactFeedbackGenerator *generator)
{
    [generator impactOccurred];
    [generator prepare];
}

#define LOPImpact(name) LOPImpactWith(LOPGenerator(UIImpactFeedbackStyle##name))

extern "C" void LOPHaptics_Play(int pulse)
{
    switch (pulse)
    {
        case 1:
            LOPImpact(Light);
            break;
        case 2:
            LOPImpact(Medium);
            break;
        case 3:
            // 사이 쉼이 짧으면 한 번으로 뭉개진다 — 안드로이드와 같이 0.1초 뒤 한 번 더.
            LOPImpact(Heavy);
            dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(0.1 * NSEC_PER_SEC)), dispatch_get_main_queue(), ^{
                LOPImpact(Heavy);
            });
            break;
        case 4:
            LOPImpact(Heavy);
            break;
        default:
            break;
    }
}
