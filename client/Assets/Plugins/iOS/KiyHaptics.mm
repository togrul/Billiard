// Taptic Engine taps for Kiy (see Runtime/Audio/Haptics.cs). 0 light, 1 medium, 2 heavy, 3 success.
#import <UIKit/UIKit.h>

extern "C" void KiyHaptic(int kind)
{
    dispatch_async(dispatch_get_main_queue(), ^{
        if (kind == 3)
        {
            UINotificationFeedbackGenerator *g = [[UINotificationFeedbackGenerator alloc] init];
            [g notificationOccurred:UINotificationFeedbackTypeSuccess];
            return;
        }
        UIImpactFeedbackStyle style = kind == 2 ? UIImpactFeedbackStyleHeavy : (kind == 1 ? UIImpactFeedbackStyleMedium : UIImpactFeedbackStyleLight);
        UIImpactFeedbackGenerator *g = [[UIImpactFeedbackGenerator alloc] initWithStyle:style];
        [g impactOccurred];
    });
}
