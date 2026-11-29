// The iOS share sheet for Kiy (see Runtime/Platform/NativeShare.cs): text and an optional link.
#import <UIKit/UIKit.h>

extern "C" UIViewController* UnityGetGLViewController(void);

static NSString* KiyShareString(const char* s)
{
    return s != NULL ? [NSString stringWithUTF8String:s] : nil;
}

extern "C" void KiyShare_Text(const char* text, const char* url)
{
    // copy the strings now: the marshalled buffers are freed when this call returns
    NSString* body = KiyShareString(text);
    NSString* link = KiyShareString(url);
    dispatch_async(dispatch_get_main_queue(), ^{
        NSMutableArray* items = [NSMutableArray array];
        if (body.length > 0) [items addObject:body];
        NSURL* u = link.length > 0 ? [NSURL URLWithString:link] : nil;
        if (u != nil) [items addObject:u];
        else if (link.length > 0) [items addObject:link];
        if (items.count == 0) return;

        UIViewController* root = UnityGetGLViewController();
        UIViewController* top = root;
        while (top.presentedViewController != nil && !top.presentedViewController.isBeingDismissed)
            top = top.presentedViewController;
        if (top == nil || top.view.window == nil)
        {
            // nothing to present from: leave it on the clipboard as the other platforms do
            [UIPasteboard generalPasteboard].string = link.length > 0 ? link : body;
            return;
        }

        UIActivityViewController* sheet = [[UIActivityViewController alloc] initWithActivityItems:items applicationActivities:nil];
        UIPopoverPresentationController* pop = sheet.popoverPresentationController;
        if (pop != nil)
        {
            // iPad shows the sheet as a popover: anchor it to the middle of the screen, without an arrow
            CGRect b = top.view.bounds;
            pop.sourceView = top.view;
            pop.sourceRect = CGRectMake(CGRectGetMidX(b), CGRectGetMidY(b), 1, 1);
            pop.permittedArrowDirections = 0;
        }
        [top presentViewController:sheet animated:YES completion:nil];
    });
}
