# Building KurdiMart

How to make a Windows `.exe` and an Android `.apk` / `.aab` from this project.

## Before the first build

1. **Unity 6.6** (6000.6.12f1) with these modules (Unity Hub → Installs → ⚙ → Add modules):
   - **Windows Build Support (IL2CPP)** for Windows.
   - **Android Build Support** with **OpenJDK** and **Android SDK & NDK Tools** for Android.
2. **Git LFS** must be installed before cloning (`git lfs install`). Without it, textures, models and sounds come in as tiny pointer files and the game looks broken.
3. Open the project once and wait for the import to finish. The generated content (city, store, products, characters, sounds) is committed, so you don't need to run **KurdiMart → Build Game Content** unless you change a generator.
4. **Scenes in the build:** File → Build Profiles → Scene List must contain, in this order:
   1. `Assets/_Game/Scenes/MainMenu.unity`
   2. `Assets/_Game/Scenes/City.unity`
5. **Online play and AI chat** need the project linked to Unity Gaming Services (Edit → Project Settings → Services). The AI key lives only in Unity Secret Manager on the server. Nothing secret is ever in a build.

## Windows (.exe)

1. File → Build Profiles → **Windows** → **Switch Platform** (only the first time).
2. Settings in the profile:
   - Architecture: **Intel 64-bit**.
   - **Development Build: off** for a release.
3. Edit → Project Settings → Player → Windows tab:
   - Scripting Backend: **IL2CPP** (faster) or Mono (builds faster while testing).
   - The quality level for Windows is **High** (Edit → Project Settings → Quality, green tick under the Windows column).
4. Press **Build**, and choose an empty folder such as `Builds/Windows` (the `Builds/` folder is git-ignored).
5. You get `KurdiMart Supermarket Simulator.exe`, the `_Data` folder and a few DLLs. To share the game, zip the **whole folder**, not just the .exe.

Run it: double-click the .exe. The first launch of voice input downloads the speech model (78 MB) once.

PowerShell, to zip a build:

```powershell
Compress-Archive -Path "Builds\Windows\*" -DestinationPath "Builds\KurdiMart-Windows.zip" -Force
```

## Android (.apk or .aab)

### One-time setup

1. File → Build Profiles → **Android** → **Switch Platform**. The first switch re-imports textures for Android and takes several minutes.
2. Edit → Project Settings → Player → Android tab:
   - **Company Name / Product Name:** set them at the top of Player settings.
   - **Package Name** (Other Settings → Identification): set your own id, for example `com.yourname.kurdimart`. The project still has Unity's template id. Google Play doesn't allow changing the id after the first upload, so pick it once.
   - **Version** (for example `0.7.0`) and **Bundle Version Code** (1, 2, 3, …): raise the code for every Play Store upload.
   - Minimum API Level: **Android 8.0 (API 26)** (already set). Target API Level: **Automatic (highest installed)**.
   - Scripting Backend: **IL2CPP**. Target Architectures: **ARM64** (Google Play requires 64-bit; ARMv7 only if you want very old phones).
   - The quality level for Android is **Medium** (Low can be chosen in the game's Settings).
3. Microphone and text-to-speech permissions are added to the manifest automatically by `KMAndroidManifestPatch`.

### Signing key (keystore)

A test `.apk` can use Unity's debug key. For Google Play you need your own keystore:

1. Player → Android → **Publishing Settings** → **Keystore Manager** → Create New → **Anywhere…**
2. Save it **outside the project folder**, for example `C:\Users\<you>\Keys\kurdimart.keystore`.
3. Choose a strong password and create an alias (key) with its own password.
4. **Back the keystore and both passwords up somewhere safe.** If you lose them you can never update the game on Google Play again (unless you use Play App Signing, which is recommended: Google keeps the real signing key and your keystore is only the upload key).
5. **Never commit the keystore** to git. `.gitignore` already blocks `*.keystore` and `*.jks`; keeping the file outside the project makes it impossible to commit by accident.

Unity forgets the keystore passwords when the Editor closes; enter them again before each release build.

### Build

- **Test on your phone (.apk):** in the Android profile, turn **Build App Bundle (Google Play)** off. Connect the phone with USB (Developer options → USB debugging on), then **Build And Run**. Or press **Build**, copy the `.apk` to the phone and open it (allow "install unknown apps").
- **Google Play (.aab):** turn **Build App Bundle (Google Play)** on, use your own keystore, and press **Build**. Upload the `.aab` in the Google Play Console.

PowerShell, to install an .apk with adb (the SDK that Unity installed):

```powershell
$adb = "C:\Program Files\Unity\Hub\Editor\6000.6.12f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe"
& $adb devices
& $adb install -r "Builds\Android\KurdiMart.apk"
```

## Performance tips

- **Windows:** High quality targets 60 fps on a mid-range PC.
- **Android:** Medium targets 30+ fps on a mid-range phone. If a phone is slow, choose **Low** in the game's Settings (no shadows, lower resolution, half-size textures).
- Android textures are capped at 1024 px (color) and 512 px (normal and mask maps) by the import overrides, which keeps the build smaller and loading faster.
- To find slow spots, make a **Development Build** with **Autoconnect Profiler** on and open Window → Analysis → Profiler while the game runs.

## Checklist before a release

- [ ] Scene list: MainMenu first, City second.
- [ ] Development Build off.
- [ ] Version / Bundle Version Code raised (Android).
- [ ] Own package name and keystore (Android, Play Store).
- [ ] Cloud Code module deployed and the `TOKENROUTER_API_KEY` secret set in the Unity Dashboard (for live AI chat).
- [ ] Play a full day: order stock, fill shelves, serve customers, end of day report.
- [ ] Test the menu in English, Arabic and Kurdish.
