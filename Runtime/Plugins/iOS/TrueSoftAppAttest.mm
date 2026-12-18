// TrueSoft Supabase SDK — 정품 앱 확인(iOS App Attest). 기기가 이 앱만의 키를 만들고 애플이 그 키를 증명한다.
// C#(AppIntegrityCheck) 이 Start 를 부른 뒤 State 를 짧게 물어본다. 검사는 서버(app-verify)가 한다.
// 권한 파일(entitlements)을 건드리지 않는다 — 애플 문서상 값이 없으면 개발 중에는 시험 서버, 배포한 앱은 운영 서버를 쓴다.
#import <Foundation/Foundation.h>
#import <DeviceCheck/DeviceCheck.h>
#import <CommonCrypto/CommonDigest.h>

// 0 대기 · 1 만듦 · 2 실패
static volatile int s_attestState = 0;
static int s_attestRun = 0;
static NSString* s_attestKeyId = nil;
static NSString* s_attestation = nil;
static NSString* s_attestError = nil;

static char* TrueSoftAppAttestCopy(NSString* s)
{
    if (s == nil) return NULL;
    const char* utf8 = [s UTF8String];
    char* out = (char*)malloc(strlen(utf8) + 1);
    strcpy(out, utf8);
    return out;
}

// 결과는 메인 스레드에서만 바꾼다. 앞서 부른 것이 늦게 끝나도 지금 것을 덮지 않는다.
static void TrueSoftAppAttestFinish(int run, NSString* keyId, NSString* attestation, NSString* error)
{
    dispatch_async(dispatch_get_main_queue(), ^{
        if (run != s_attestRun) return;
        s_attestKeyId = [keyId copy];
        s_attestation = [attestation copy];
        s_attestError = [error copy];
        s_attestState = error == nil ? 1 : 2;
    });
}

static NSString* TrueSoftAppAttestErrorText(NSError* error)
{
    return error == nil ? @"unknown" : [NSString stringWithFormat:@"%@ %ld", error.domain, (long)error.code];
}

extern "C" void TrueSoftAppAttest_Start(const char* challenge)
{
    s_attestState = 0;
    s_attestKeyId = nil;
    s_attestation = nil;
    s_attestError = nil;
    int run = ++s_attestRun;

    if (@available(iOS 14.0, *)) {
        DCAppAttestService* service = [DCAppAttestService sharedService];
        if (!service.isSupported) {
            TrueSoftAppAttestFinish(run, nil, nil, @"not_supported");
            return;
        }
        NSData* text = [[NSString stringWithUTF8String:challenge] dataUsingEncoding:NSUTF8StringEncoding];
        unsigned char digest[CC_SHA256_DIGEST_LENGTH];
        CC_SHA256(text.bytes, (CC_LONG)text.length, digest);
        NSData* hash = [NSData dataWithBytes:digest length:CC_SHA256_DIGEST_LENGTH];

        [service generateKeyWithCompletionHandler:^(NSString* keyId, NSError* keyError) {
            if (keyId == nil) {
                TrueSoftAppAttestFinish(run, nil, nil, TrueSoftAppAttestErrorText(keyError));
                return;
            }
            [service attestKey:keyId clientDataHash:hash completionHandler:^(NSData* attestation, NSError* attestError) {
                if (attestation == nil) {
                    TrueSoftAppAttestFinish(run, nil, nil, TrueSoftAppAttestErrorText(attestError));
                    return;
                }
                TrueSoftAppAttestFinish(run, keyId, [attestation base64EncodedStringWithOptions:0], nil);
            }];
        }];
    } else {
        TrueSoftAppAttestFinish(run, nil, nil, @"not_supported");
    }
}

extern "C" int TrueSoftAppAttest_State() { return s_attestState; }
extern "C" char* TrueSoftAppAttest_KeyId() { return TrueSoftAppAttestCopy(s_attestKeyId); }
extern "C" char* TrueSoftAppAttest_Attestation() { return TrueSoftAppAttestCopy(s_attestation); }
extern "C" char* TrueSoftAppAttest_Error() { return TrueSoftAppAttestCopy(s_attestError); }
