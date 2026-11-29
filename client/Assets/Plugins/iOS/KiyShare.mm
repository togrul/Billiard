// The iOS share sheet for Kiy (see Runtime/Platform/NativeShare.cs): text, an optional link and an optional picture
// (the PNG ShareCard writes to the cache).
#import <UIKit/UIKit.h>

extern "C" UIViewController* UnityGetGLViewController(void);

static NSString* KiyShareString(const char* s)
{
    return s != NULL ? [NSString stringWithUTF8String:s] : nil;
}

// on the main queue: the picture first (apps that take one picture use it), then the text and the link
static void KiyShareShow(NSString* body, NSString* link, NSString* imagePath)
{
    dispatch_async(dispatch_get_main_queue(), ^{
        NSMutableArray* items = [NSMutableArray array];
        // a picture that cannot be read is left out: the share is then text and link, as before
        UIImage* image = imagePath.length > 0 ? [UIImage imageWithContentsOfFile:imagePath] : nil;
        if (image != nil) [items addObject:image];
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

extern "C" void KiyShare_Text(const char* text, const char* url)
{
    // copy the strings now: the marshalled buffers are freed when this call returns
    KiyShareShow(KiyShareString(text), KiyShareString(url), nil);
}

extern "C" void KiyShare_Image(const char* text, const char* url, const char* imagePath)
{
    KiyShareShow(KiyShareString(text), KiyShareString(url), KiyShareString(imagePath));
}
