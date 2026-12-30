# Sarı Dolmuş

3D dolmuş sürme oyunu. Üç parça:
- `unity/SariDolmus/`: **asıl geliştirme burada.** Unity 6 (6000.6.9f1) + URP 17.6 + yeni Input System, C#.
- `blender/`: modelleri kodla üreten bpy scriptleri (dolmuş, otomobil, ağaçlar); FBX'leri `unity/SariDolmus/Assets/Resources/Models/` içine yazar.
- `index.html`: eski tarayıcı sürümü (Three.js r160, tek dosya). Hâlâ çalışır ama artık referans değil; yeni özellik buraya eklenmez.

Alt klasörlerin kendi notları var: [unity/CLAUDE.md](unity/CLAUDE.md), [blender/CLAUDE.md](blender/CLAUDE.md). Yol haritası ve durum: [docs/GERCEKCILIK_PLANI.md](docs/GERCEKCILIK_PLANI.md). Repo araştırması: [docs/ARASTIRMA.md](docs/ARASTIRMA.md).

## Komutlar
- C# hızlı derleme kontrolü (lisans ya da kapalı editör gerekmez): `powershell -ExecutionPolicy Bypass -File tools/compile-check.ps1` → `COMPILE OK`. Bir C# değişikliğini bitmiş saymadan önce çalıştır.
- Unity editör açıkken bile çalışan testler (projenin `%TEMP%` altındaki kopyası üzerinde):
  - gerçek Unity derlemesi: `tools/unity-test.ps1 compile`
  - otomatik oyun testi, ekran görüntüsü ve telemetri: `tools/unity-test.ps1 shots <MUTLAK_klasör>`
  - yeni bir modeli asıl projeye koymadan denemek: `-Overlay "<mutlak.fbx>=Assets/Resources/Models/Dolmus.fbx"` (kullanıcı Play modundayken asset değiştirmek oturumunu bozar)
  - ışık bake: `tools/unity-test.ps1 method SariDolmus.EditorTools.CityBake.BuildAndBake`
- Modelleri üret: `powershell -ExecutionPolicy Bypass -File blender/build_all.ps1`
- Gerçek harita: ham OSM `data/osm/huzurevleri.osm.json` → `tools/osm-convert.ps1` → `Assets/Resources/Map/Huzurevleri.json`. Ayrıntı: `docs/HARITA_OSM.md`. Veri ODbL; atıf zorunlu.
  - Linux'ta (PowerShell yok) aynı dönüştürücü: `python3 tools/osm_convert.py --in <ham.json> --half 500 --out <çıktı>` (aynı baytları yazar; `--boundary <geojson> --buffer <m>` ile poligona göre keser). `.ps1` Windows için duruyor. Oyundaki tam mahalle haritası `Assets/Resources/Map/HuzurevleriTam.json` (otoyol çıkarılmış, köprü/alt geçit kesilmiş); üretme komutu `docs/HARITA_OSM.md` → "Tam mahalle oyunda". `data/osm/HuzurevleriTam.json` 2026-12-06'nın ham dönüşümü (otoyollu).
  - Camilerin yan dosyası `Resources/Map/HuzurevleriTamCamiler.json`: `python3 tools/osm_mosques.py` (ham OSM + oyun haritası + `blender/mosque_layout.py`; sokak bantları `tools/osm_clearance.py`, bir parça sokağa 0,3 m'den yakınsa hata verir). Harita JSON'u ya da cami parça ölçüleri değişince yeniden çalıştır.
  - Overpass sorgularında sayıları `InvariantCulture` ile yaz; Türkçe ondalık virgülü 400 hatası verdi.
  - Overpass yanıtını `Invoke-WebRequest ... .Content` ile kaydetme: charset başlığı olmadığı için Latin-1 okuyor, adlar "80. YÄ±l Caddesi" diye bozuluyor (dolmuş başlangıç yolunu bulamadı). `-OutFile` ile bayt olarak kaydet ya da `RawContentStream`'i UTF-8 çöz.
- Seslendirme (Windows "Tolga" tr-TR sesi, çevrimdışı): `tools/make-voices.ps1` → `Assets/Resources/Voice/<anahtar>_<n>.wav`. Türkçe karakter içeren `.ps1` dosyaları **BOM'lu UTF-8** kaydedilmeli; Windows PowerShell 5.1 BOM'suz dosyayı ANSI okuyup metni bozuyor.
- Web sürümü: `npx serve .` → http://localhost:3000
- Windows kurulumu:
  - derleme (kopya projede, editör açık olabilir): `$env:SD_BUILD_OUT='<MUTLAK>\Build\SariDolmus'; tools/unity-test.ps1 method SariDolmus.EditorTools.BuildWindows.Build` (çıktı yolu ortam değişkeniyle verilir; `-File` ile çağrılan betiğe dizi argüman geçmiyor). İlk derleme shader'lar yüzünden ~11 dk.
  - tek dosya kurulum: `tools/make-installer.ps1` → `dist/SariDolmus_Kurulum_<sürüm>.exe` (Windows'un IExpress'i; kullanıcı klasörüne kurar, yönetici gerekmez, Uygulamalar listesinde kaldırıcı var; `/Q` sessiz kurar)
  - derleme Unity açılış ekranını kapatır ve sahne listesinin başına üretilmiş boş `Boot` sahnesini koyar (oyunun kendi açılışı, `UI/Intro.cs`); iki platformda da aynı `BuildWindows.Run`.
  - sürüm tek yerde: `GameVersion.Current` (`Assets/Scripts/Core/GameSettings.cs`); menülerde görünür, derleme `bundleVersion`'a yazar
  - yayın + otomatik güncelleme: `tools/release.ps1 -Version x.y.z` (git + `gh` gerekir, `GameVersion.UpdateRepo` dolu olmalı). Kurulu oyun açılışta GitHub'daki son sürümü denetler, menüde "Güncelle" çıkar, kurulum dosyasını indirip sessizce kurar.
  - kurulu oyunu test etmek: `Build\SariDolmus\SariDolmus.exe -sdShots <MUTLAK_klasör>` (AutoShot oyuncuda da çalışır)
    - Oyun, kullanıcının son ekran ayarıyla açılır (`HKCU\Software\SariDolmus\Sari Dolmus`, şu an 2880×1659); ölçümler buna göre değişir.
    - `-screen-width/-height/-fullscreen` argümanları bu kayda yazılır; testten sonra eski değerleri geri koy.

- Linux sürümü (CachyOS makinesi; editör `~/Unity/Hub/Editor/6000.6.9f1/Editor/Unity`, lisans Unity Hub'dan):
  - Bu makinede editör varsayılan olarak OpenGL açılıyor ve OpenGL'de APV bake yapılmıyor (`Lightmapping.Bake = False`). Bake ve derlemede her zaman `-force-vulkan` ver.
  - bake: `Unity -batchmode -force-vulkan -projectPath unity/SariDolmus -executeMethod SariDolmus.EditorTools.CityBake.BuildAndBake` (OsmBake.Bake için `-quit` de ekle; tam mahalle ~51 dk, 1 km harita ~22 dk idi)
  - derleme: `SD_BUILD_OUT=$PWD/Build/SariDolmus-Linux Unity -batchmode -force-vulkan -projectPath unity/SariDolmus -executeMethod SariDolmus.EditorTools.BuildWindows.BuildLinux` (~10 dk). API listesi Vulkan + OpenGL Core. OpenGL Core yüzünden raporda errors=1 çıkar (URP Lit "maximum cbuffer exceeded", X4567); kullanılmayan yedeği etkiler, zararsız. Listeden çıkarma: yalnız Vulkan'lı oyuncu X11/XWayland'de pencere açarken sonsuza kadar takıldı (2026-11-29). Takılmayı `timeout` öldürmüyor, `-s KILL` ver. Wayland için `-force-wayland` da çalışıyor.
  - Testler (`-sdShots`) oyuncunun ayar dosyasına (`~/.config/unity3d/SariDolmus/Sari Dolmus/prefs`) yazmıyor; testten sonra o dosyayı yedekten geri yazma. 2026-11-29'da yazıldı ve Zeynel'in araç seçimi gibi yeni ayarlarını eski hâline döndürdü.
  - kurulum: `tools/install-linux.sh` → `~/Oyunlar/SariDolmus` + uygulama menüsü; kaldırma `--remove`. Oyun içi güncelleyici Linux'ta kapalı (Windows kurulum exe'si indiriyor).
  - Linux'tan Windows yayını: editöre Windows Build Support (Mono) modülü kurulu (`PlaybackEngines/WindowsStandaloneSupport`). `BuildWindows.Build` aynı komutla çalışır (`SD_BUILD_OUT=$PWD/Build/SariDolmus`); kurulum exe'si `tools/make-installer.sh` (aynı `Setup.cs`, Unity'nin içindeki Roslyn + .NET Framework 4.7.1 referanslarıyla derlenir). Yayına ayrıca `SariDolmus_Linux_<sürüm>.tar.gz` eklenir; güncelleyici yalnız `*Kurulum*.exe` aradığı için çakışmaz.
  - Bake ve derleme asıl projede çalışır (Windows'taki `%TEMP%` kopyası yok): `ProjectSettings`, `Assets/Settings`, sahne ve `LightingData` dosyaları değişir. Bunları commit etme; sahneler bu makinenin `Assets/Generated` GUID'lerine bağlanır.
  - Ekran çözünürlüğü ve ölçüm (2026-12-07): `-force-wayland` ile oyuncu mantıksal 1440×900 açılır (Wayland ölçeği 2) ve tercihlere 1440×900 yazar; performans ölçümü için `-force-wayland -screen-fullscreen 0 -screen-width 2880 -screen-height 1800` ver: pencere 2880×1800 açılır, tercihler değişmez. Bayraksız (X11/XWayland) da 2880×1800 açar ama 2026-12-07 gecesi bir GPU sıfırlamasından sonra art arda pencere açarken takıldı (eski 0.7.0 derlemesi de). Her koşudan sonra `prefs`'teki `Screenmanager Resolution Width/Height/Use Native` 2880/1800/1 olmalı. Güç profili "power-saver/quiet"ken GPU ve CPU süreleri ısınınca 1–2 dakikada ~%50 uzar: ardışık koşuları değil, aynı koşudaki eşli A/B'yi karşılaştır (`-sdPerf`, unity/CLAUDE.md Performans).
  - AutoShot'un 0–60 ve tam kilit ölçümleri trafik yüzünden ara sıra bozuluyor: koşulardan biri 20,0 s (zaman aşımı) ya da büyük yarıçap verir, takılan koşu her seferinde değişir. Fizik hatası değil; iki koşuya birden bak.

- Android sürümü (2026-12-30; paket `com.zeynelgun.saridolmus`, Play adı "Sarı Dolmuş: Adana Sokakları"):
  - derleme projenin kopyasında (`~/.cache/sari-dolmus-scratch/SariDolmus-android`; asıl proje masaüstü platformunda kalır): `tools/build-android.sh --sync` → `Build/Android/SariDolmus-<sürüm>.aab` (~8 dk); `--apk` deneme APK'sı (~3 dk), `--dev` geliştirme oyuncusu. İmza `~/Belgeler/sari-dolmus-anahtar/keystore.properties`'ten Gradle'a geçer; parola hiçbir proje dosyasına ya da günlüğe yazılmaz (`Assets/Editor/BuildAndroid.cs`).
  - Ayarlar `BuildAndroid.cs`'te: IL2CPP, yalnız arm64, yalnız Vulkan 1.1, Android 10+ (API 29), hedef API 36, yalnız yatay, `stripEngineCode` kapalı. APV disk akışı kapalı olmalı (Android'de akış dosyası pakete girmiyor, ışık simsiyah kalıyordu).
  - Telefonda (`Phone.On`) kapalı olanlar: online, sesli sohbet, güncelleyici; pakette hiç izin yok. Arayüz `UI/MobileHud.cs`, `MobileMenus.cs`, `TouchControls.cs`. Kalite Otomatik, Düşük'ten başlar. Araç adları markasız ("Dizel dolmuş" / "Elektrikli dolmuş").
  - **Telefonda direksiyon orantılıdır** (1.0.2, 2026-12-30; Zeynel telefonda: "direksiyonu kullanmak zor"). 1.0.1'e kadar simit iki tuştu (sol yarı tam sol, sağ yarı tam sağ). Şimdi `TouchControls.SteerAxis` (−1…+1): başparmağın simidin ortasından yana uzaklığı / (yarıçap × 0,92), ölü bölge 0,06, eğri üs 1,4 (yarı yolda ≈ 0,35). Parmak ortaya yakın konduysa (erişimin ilk %25'i) konduğu yer "düz" sayılır, %70'ten dışarıda simidin göbeği; arası harmanlanır (kimse bakmadan tam ortayı bulamaz; kenara dokunmak yine o yöne kırar). Parmak kaldırılana kadar direksiyonu tutar, simidin dışına taşınca tam kilitte kalır. `Inp.Steer` klavye/otomatik girişte ±1, yoksa bu eksen; `BusController` parmak simitteyken 4,5/s ile izler (klavye 2,2/s aynen). Çizilen simit parmağı izler (`SteerShown` × 100°). Hassasiyet ayarı Ayarlar → Oyun → Direksiyon (`GameSettings.SteerFeel`, PlayerPrefs `sd.SteerFeel`; Zeynel: "hassasiyet ayarı oyun içinde olması gerekir mi"): Yumuşak (erişim 1,0, üs 1,9; yarı yolda ≈ 0,20) / Normal (varsayılan) / Keskin (erişim 0,78, üs 1,0; ≈ 0,56) → `TouchControls.SteerReachBy / SteerCurveBy`. Test satırları `touch: analog …` (`-sdTouchShots`; `feel 0` / `feel 2` satırları dahil). Yalnız öykünücüde, kodla üretilen parmakla sınandı; elde nasıl durduğu telefonda denenmeli.
  - Cihazda test: `adb shell "am start -n com.zeynelgun.saridolmus/com.unity3d.player.UnityPlayerActivity -e unity '<argümanlar>'"`. `-sdShots` klasörü mutlak ve uygulamanın kendi alanında olmalı: `/sdcard/Android/data/com.zeynelgun.saridolmus/files/<ad>`, sonra `adb pull`. Dokunmatik dizi `-sdTouchShots <klasör>` tek başına verilir (`-sdShots` ile birlikte çalışmadı; `Debug/AutoShotTouch.cs`). Kamera ve kar denetimi `-sdTouch -sdCamShots <klasör> [-sdMap Huzurevleri|SampleScene]` (`Debug/AutoShotCam.cs`; `cam: hold …` satırlarında `adb exec-out screencap` ile gerçek 20:9 ekran alınır, `Shot()` 16:9 çeker). AAB'yi cihaza kurmak: `bundletool build-apks --connected-device` + `install-apks`.
  - Deneme APK'sı (`--apk`) deneme imzalıdır; Play imzalı kurulumun üstüne `adb install -r` sessizce kurmaz (`INSTALL_FAILED_UPDATE_INCOMPATIBLE`), önce `adb uninstall com.zeynelgun.saridolmus`.
  - Öykünücü: `~/Android/Sdk/emulator/emulator -avd SariDolmus_Test -port 5584 -no-window -no-audio -gpu host -feature Vulkan`. Öykünücünün Vulkan katmanı arka plana atıp dönerken bir kez çöktü; gerçek telefonda denenmedi. Paket yalnız arm64; x86_64 imajlardan yalnız `android-35` arm64'ü çevirerek çalıştırıyor (`android-33` imajına kurulmuyor: NO_MATCHING_ABIS). Az bellek denemesi: komuta `-memory 3072` ekle. Android 15'te `adb pull` için uygulama klasörünü okumak `adb root` ister (iş bitince `adb unroot`).
  - **Parçacık tuzağı:** boş, dünya uzaylı bir parçacık sisteminin sınır kutusu dünyanın sıfır noktasındadır; "Automatic" kesme kipinde sıfır noktası görüşte değilse sistem hiç başlamaz. Gerçek haritada yağmur bu yüzden hiç yağmıyordu (masaüstünde de). `Atmosphere.Particles` artık `AlwaysSimulate`.
  - Mağaza malzemesi ve Play formu yanıtları `store/` (görseller `python3 store/uret.py`, metinler `store/metin/`, yanıtlar `store/play-formlari.md`).

## MCP
- **blender** (`mcp-for-blender`): local scope'ta kayıtlı, telemetri kapalı. Blender açılıp N paneli → "MCP for Blender" → sunucu başlatılmalı (port 9876). Tekrarlanabilir modeller yine `blender/make_*.py` içine yazılır; MCP sadece deneme ve kontrol için.
- **UnityMCP** (`com.coplaydev.unity-mcp` 10.3.0, OpenUPM): `http://127.0.0.1:8090/mcp`.
  - Port 8080 bu makinede başka bir program ("AgentService") tarafından kullanılıyor. Unity'nin MCP ayarları (port 8090, açılışta otomatik başlatma) `BatchTools.SetupMcp` ile ya da doğrudan kayıt defterine yazıldı; proje açılınca sunucu kendiliğinden başlar.
  - Unity'deki "Configure Claude Code" düğmesine basma: kaydı yanlış klasöre yazıyor.
  - MCP araçları, kayıttan sonra açılan yeni bir Claude oturumunda görünür.
- uv'nin Python indirmesi bu makinede bozuk. `uvx`'i `--python <uv\python\cpython-3.12.16...\python.exe>` ve `UV_PYTHON_DOWNLOADS=never` ile çalıştır.

## Kurallar
- Arayüz metinleri Türkçe, kod yorumları İngilizce.
- Dokular, sesler ve modeller öncelikle kodla üretilir. Hazır modeller: Zeynel 6 Ara 2026'da **yalnız CC0** (kamu malı) hazır modellere izin verdi; başka lisans (CC-BY, ücretli vb.) yine onay ister. İndirilenler git dışındaki `assets-staging/` klasöründe durur; oyuna girecek dosya bir `blender/make_*.py` betiğiyle dönüştürülüp `Assets/Resources/Models/` altına yazılır, kaynak, lisans ve hangi dosyanın nereye girdiği `docs/HAZIR_MODELLER.md`'ye not edilir (lisans metinleri `Assets/ThirdParty/`). Şu an oyunda olan: şoför kolları (`DriverArms.fbx`, Quaternius CC0).
- GPL lisanslı repolardan kod kopyalama; MIT/Apache/BSD/Zlib/CC0 olanlar uygun.
- `.unity`, `.prefab`, `.asset`, `.meta` YAML dosyalarını elle düzenleme. Ayarları koddan uygula (`Assets/Editor/RenderSetup.cs`), sahneyi Editor script'iyle kur (`CityBake.cs`).

## Tuzaklar
- `Rng` sabit tohumlu (seed=11) ve şehir düzenini belirliyor. Mevcut çağrıların arasına yeni `Rng` çağrısı ekleme. Yeni rastgele yerleşim gerekiyorsa `MatLib.Hash(x, y, seed)` kullan (sokak mobilyası, sinyal ofsetleri, normal map'ler böyle).
- Eksenler: Unity'de araç `+Z` ileri, `+X` sağ; kapı sağda, trafik sağdan akar (`Traffic.LANE = -3.4`). Blender'da ön `+Y`, sağ `+X`. Bu eşleme AutoShot testiyle doğrulandı.
- `CityBuilder` çıktısını değiştirdiysen (bina, doku, ağaç, park eden araç) bake'i tekrar çalıştır; sahnedeki `CityBaked` kopyası eski kalır.
- Para birimi HUD'da "TL" yazılıyor, çünkü Unity'nin varsayılan fontunda ₺ glifi yok.
- Türkçe metin içeren BOM'suz bir dosyayı Windows PowerShell 5.1'de `Get-Content | Set-Content` ile düzenleme. Dosyayı ANSI okuyup "İ/Ş/Ğ"yi bozuyor (FacadeLife.cs'de yaşandı). Edit aracını kullan.

## Bilinen eksikler
- Kullanıcı oynayıp geri bildirim veriyor; doğrulama ağırlıkla AutoShot görüntüleri ve telemetriyle yapılıyor. HUD (IMGUI) batch görüntülerinde görünmüyor.
- `Assets/Generated` (bake çıktısı) ~270 MB, çünkü mesh'ler YAML metin olarak kaydediliyor. Diskte yer kaplıyor ama RAM'de yükü yok; `CityBake` ile yeniden üretilebilir.
- Yayalar trafikle fiziksel olarak çarpışmıyor (sadece yaya geçidinde arabalar onları bekliyor). Sol dönüşte karşıdan gelen araca yol verme yok.
- Gece ışığı için bake edilmiş bir gece senaryosu yok; APV gündüz bake'i `ProbeVolumesOptions.intensityMultiplier` ile karartılıyor.
