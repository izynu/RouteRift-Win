#!/usr/bin/env bash
# Launch gate validator. Non-zero exit blocks a "production launch" claim.
# It checks what can be checked automatically; legal/domain/provider gates are
# reported as OPEN and must be confirmed by a human.
set -uo pipefail
fail=0
ok(){ printf 'PASS  %s\n' "$1"; }
no(){ printf 'OPEN  %s\n' "$1"; fail=1; }

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

# banned visual patterns in the website
if grep -rqiE 'purple|#(8b5cf6|a855f7|7c3aed)|border-radius:\s*999(9)?px' website/ 2>/dev/null; then
  no "website contains banned purple/pill patterns"; else ok "no purple/pill patterns"; fi

# em dashes in published html
if grep -rq $'—' website/*.html 2>/dev/null; then no "em dash present in website copy"; else ok "no em dashes"; fi

# custom domain
if [ -f website/CNAME ]; then ok "custom domain CNAME present"; else no "custom domain not configured (needs owner)"; fi

# legal placeholders
if grep -qiE '\[.*(operator|legal|address|jurisdiction).*\]' website/terms.html 2>/dev/null; then
  no "Terms still contains legal placeholders (needs owner)"; else ok "Terms has no placeholders"; fi

# provider e2e evidence
if grep -q 'PASS.*end-to-end.*gateway' docs/TESTING_STRATEGY.md 2>/dev/null; then
  ok "provider end-to-end recorded"; else no "provider end-to-end not verified (needs gateway)"; fi

echo
[ "$fail" = 0 ] && echo "ALL GATES PASS" || echo "LAUNCH BLOCKED: some gates are OPEN"
exit "$fail"
