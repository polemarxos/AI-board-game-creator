#!/bin/sh
# Rebuilds classes.dex (the phone app's code, the same for every game) after MainActivity.java or Lan.java changed.
# Needs: javac (JDK 17+), android.jar (platform 35) and d8.jar (Android build-tools 35).
# Usage: ANDROID_JAR=/path/android.jar D8_JAR=/path/d8.jar sh build-dex.sh
set -e
cd "$(dirname "$0")"
rm -rf /tmp/bgs-dex && mkdir -p /tmp/bgs-dex/obj /tmp/bgs-dex/out
javac -encoding UTF-8 --release 8 -nowarn -Xlint:-options -cp "$ANDROID_JAR" -d /tmp/bgs-dex/obj MainActivity.java Lan.java
java -cp "$D8_JAR" com.android.tools.r8.D8 --release --min-api 21 --lib "$ANDROID_JAR" --output /tmp/bgs-dex/out $(find /tmp/bgs-dex/obj -name '*.class')
cp /tmp/bgs-dex/out/classes.dex classes.dex
echo "classes.dex rebuilt"
