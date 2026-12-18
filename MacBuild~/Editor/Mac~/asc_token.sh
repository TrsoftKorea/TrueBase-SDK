#!/bin/zsh
# Prints an App Store Connect API JWT (ES256, 10 min) from $ASC_ENV or ~/private_keys/asc.env.
ENVF=${ASC_ENV:-$HOME/private_keys/asc.env}
[[ -f "$ENVF" ]] || { echo "App Store Connect 키 없음: $ENVF" >&2; exit 2; }
source "$ENVF"
b64() { openssl base64 -A | tr '+/' '-_' | tr -d '='; }
now=$(date +%s)
h=$(printf '{"alg":"ES256","kid":"%s","typ":"JWT"}' "$ASC_KEY_ID" | b64)
p=$(printf '{"iss":"%s","iat":%d,"exp":%d,"aud":"appstoreconnect-v1"}' "$ASC_ISSUER_ID" $now $((now+600)) | b64)
der=$(printf '%s.%s' "$h" "$p" | openssl dgst -sha256 -sign "$ASC_KEY_PATH" | xxd -p | tr -d '\n')
sig=$(python3 -I -c "
import sys,binascii,base64
d=binascii.unhexlify(sys.argv[1]);i=2
def rd(i):
    l=d[i+1];v=d[i+2:i+2+l];return v,i+2+l
r,i=rd(i);s,i=rd(i)
f=lambda x:x.lstrip(b'\0').rjust(32,b'\0')
print(base64.urlsafe_b64encode(f(r)+f(s)).decode().rstrip('='))" "$der")
echo "$h.$p.$sig"
