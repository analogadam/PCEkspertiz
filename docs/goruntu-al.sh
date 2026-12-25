#!/bin/sh
# Görünmez ekran görüntüleri (Git Bash). Pencere veya UAC istemi açmaz.
cd "$(dirname "$0")/.." || exit 1
mkdir -p docs/goruntuler
S="$(cygpath -w "$PWD/docs/goruntuler")"
X=Uygulama/PCEkspertiz.exe
PCEKSPERTIZ_SHOT="$S\\gercek.png" PCEKSPERTIZ_RAPOR="$S\\gercek.html" $X
export PCEKSPERTIZ_DEMO=1
PCEKSPERTIZ_SHOT="$S\\demo.png" PCEKSPERTIZ_RAPOR="$S\\demo.html" $X
export PCEKSPERTIZ_KLAVYE=bitti PCEKSPERTIZ_NUMPAD=1
PCEKSPERTIZ_BOYUT=1366x700 PCEKSPERTIZ_SHOT="$S\\demo-1366.png" $X
PCEKSPERTIZ_BOYUT=683x2050 PCEKSPERTIZ_SHOT="$S\\demo-dar.png" $X
PCEKSPERTIZ_EKRAN=piksel PCEKSPERTIZ_BOYUT=1366x768 PCEKSPERTIZ_SHOT="$S\\piksel.png" $X
unset PCEKSPERTIZ_NUMPAD PCEKSPERTIZ_DEMO
PCEKSPERTIZ_KLAVYE=sinama PCEKSPERTIZ_SHOT="$S\\klavye-sinama.png" $X && echo "klavye akışı: geçti" || echo "klavye akışı: KALDI"
