# Blender scriptleri

Blender 5.3: `C:\Program Files\Blender Foundation\Blender 5.3\blender.exe`. Linux makinesinde (CachyOS) Blender 4.5.15: `~/Applications/blender-4.5.15-linux-x64/blender`; `make_dolmus.py` ve `tools/preview.py` bu sürümde de çalışıyor (2026-11-29). Her `make_*.py` sahneyi sıfırdan kurar (`read_factory_settings(use_empty=True)`) ve FBX dışa aktarır. `out/*.blend` dosyaları kaynak değil, sadece bakmak ve elle denemek için üretilir.

## Çalıştırma ve doğrulama
- Hepsi: `blender/build_all.ps1`. Yeni bir script eklediğinde `$jobs` listesine de ekle.
- Tek script: `blender --background --factory-startup --python-exit-code 1 --python blender/make_dolmus.py -- --out unity/SariDolmus/Assets/Resources/Models/Dolmus.fbx --blend blender/out/Dolmus.blend`
- Görsel kontrol: modeli değiştirdikten sonra render al ve PNG'lere bak.
  - `blender --background blender/out/Dolmus.blend --python-exit-code 1 --python blender/tools/preview.py -- <MUTLAK_yol_öneki>` → 2 dış, 3 iç görünüm
  - `blender/tools/section.py`: kesit ve tavansız plan görünümü
  - Çıktı öneki mutlak yol olmalı, göreli yol verilirse Blender dosyayı yazmaz.
- Python hatasında çıkış kodu 1 olur. Başarılı çalışma `[make_*] exported` satırı basar.

## Unity ile sözleşme
- Ölçü metre. Kod "JS uzayında" yazılır (x aracın solu, y yukarı, z ileri; index.html ile aynı) ve `js()` ile Blender'a çevrilir: ön = Blender `+Y`, sağ (kaldırım ve kapı tarafı) = Blender `+X`. Unity'de bu `+Z` ileri ve `+X` sağ olur, yani Unity x = -JS x.
- Eksen eşlemesi Unity'de AutoShot testiyle doğrulandı: Unity X = Blender X, Unity Z = Blender Y. Teoriden türetilen ilk varsayım (ön = `-Y`) aracı 180° ters çıkarmıştı. Eksen ayarına dokunursan testi tekrar çalıştır.
- FBX ayarları: `axis_forward="-Z"`, `axis_up="Y"`, `bake_space_transform=True`, `apply_scale_options="FBX_SCALE_ALL"`. Unity tarafı `Assets/Editor/BatchTools.cs` → `ModelImportRules`.
- Unity'nin isimle aradığı objeler: `Body`, `Door`, `SteeringWheel`, `Wheel_FL/FR/RL/RR`, `Needle_Speed`, `Needle_Rpm`, `DashFan`. Origin'leri döndükleri noktada (göbek, gösterge merkezi), kapı için kapalı konumda olmalı (`set_origin`).
  - İbreler sıfırda (sol alt, -135°) dışa aktarılır; `BusModel.SetGauges` onları gösterge yüzüne dik eksende (direksiyon kolonu ekseni `(0, .423, -.906)`) saat yönünde 270° çevirir. Gösterge yerini değiştirirsen `BusModel.DialAxis` ve `FanAxis`'i de güncelle.
  - Şoför görüşü kontrolü: `preview.py` → `_int_driver_game.png` (Unity iç kamerasıyla aynı göz/açı), `_int_cluster.png`, `_int_stack.png` (radyo/klima yakın çekim), `_int_glovebox.png`.
- Yazılar (gösterge rakamları, radyo ekranı, tuş etiketleri) `text()` ile gerçek mesh olarak üretilir: düz, üçgenlenmiş, tek yüzlü, ön yüz izleyiciye bakar. Gösterge yüzünde `CL_RIGHT/CL_UP`, ön panelde `dash_text()` kullan. Fabrika fontu kullanılıyor; Türkçe karakter denenmedi, ASCII tercih et.
- Unity'nin isimle aradığı empty'ler:
  - `Seat_00` … `Seat_13`: yolcu kalça noktaları, 14 = `Mission.Cap`
  - `Seat_Driver`
  - `Eye_Driver`, `Eye_Passenger`: iç kameralar
- Materyal adları Unity'de davranışı belirler:
  - adında `Tail` geçen → fren lambası
  - `Glass` geçen → saydam yapılır
  - `InteriorLight` → ışık yayar
  - `DialMarks`, `Needle`, `Gauges`, `DisplayText`, `LedGreen` → `BusModel` emisyon verir (FBX emisyonuna güvenme)
- Gövde içi boş bir kabuk: Solidify (iç yüzeylere `InteriorPanel` materyali) ve ardından Boolean (EXACT) ile pencere/kapı boşlukları açılır. `join()` modifier'ları önce uygular; elle join yaparsan modifier'lar kaybolur.
- Konkav n-gon bırakma, Unity bunları yanlış üçgenler.
- `obox`/`box` kutu izdüşümlü UV üretir (metre başına 4 doku tekrarı). Unity `WoodTrim` ve `SeatFabric` malzemelerine kodla üretilen ahşap/kumaş dokusunu bu UV'lerle koyar; silindir ve torus'ta UV yok (düz renk).
- Hafif ticari araçlar (`make_van.py --kind van|pickup` → `Van.fbx`, `Pickup.fbx`):
  - Sözleşme `make_car.py` ile aynı: `Paint` beyaz (Unity örnek başına boyar), `TailLight`, `Wheel_*`.
  - Boylar 4,7 m ve 5,1 m. Unity'de `Traffic.Car.len` bu boylara göre ayarlı; modeli uzatırsan onu da güncelle.
- Ağaçlar (`make_trees.py`, `--outdir` ile başka klasöre yazılabilir):
  - Materyal sırası Unity'nin mevsim/ıslaklık eşlemesi için sabit: `Bark`, `LeafInner`, `Leaf*`; palmiyede `PalmBark`, `Frond`, `Dates`.
  - Türler: çınar, servi, palmiye, turunç (`Tree_Turunc`; meyve hem dokuda hem küçük toplar) ve kızılçam (`Tree_Pine`).
  - Yaprak adında `Evergreen` geçen malzeme sonbaharda sararmaz (`Atmosphere`). Servi ve palmiye de sararmaz.
  - Yaprak kartlarının normalleri taç merkezinden dışarı bakar (`crown_normals`, özel split normal): taç tek bir hacim gibi ışıklanır.
  - Unity'de yaprak malzemeleri opak, alpha clip'li, speküler ve yansıması kapalı (`ModelImportRules`). Kurallar değişince oradaki `GetVersion()` sayısını artır.
  - Bmesh ile yeni UV katmanı açarken adı ortak `UV` sabiti olmalı. Blender 5 bmesh'te isimsiz katmanı "Float2" diye adlandırıyor; iki ayrı UV seti olunca Unity yaprak kartlarını yanlış UV ile çizip görünmez yapıyor.
- Dolmuş gövdesi Karsan J9/J10 tipi düz burun (profil `profile_points`, ön cam `WS_*`). Kokpit (`_cab_start`'tan direksiyon kolonuna kadar olan parçalar, ibreler, fan, direksiyon, ön koltuklar, `Eye_Driver`) eski uzun kaputlu konumunda yazılı ve blok hâlinde `CAB_DZ` (0,45 m) öne taşınıyor. Yeni kokpit parçası eklerken eski koordinatlarla yaz. `preview.py` bu kaymayı `Eye_Driver`'dan okur. Unity tarafında güzergâh tabelası ve saçak z'si (`BusModel`) ön cama bağlı; ön camı oynatırsan onları da güncelle. Aynısı silecekler ve cam damlaları (`Windscreen.cs`) için de geçerli. Silecekler modelde yok, Unity'de kuruluyor.
- e-JEST (`make_ejest.py` → `EJest.fbx`): `make_dolmus.py`'nin args/malzeme/yardımcı/kabuk bölümlerini ve `dial`, `dash_knob`, `dash_button`, `frame` fonksiyonlarını kendi kaynağından `exec` ile alır; J10 betiğinde bu bölümlerin sınır yorumlarını (`# window openings (JS space)` ve `def ...`) değiştirirsen e-JEST kırılır. Ölçüler katalogdan; Unity karşılıkları `VehicleSpec.EJest` (ön cam çizgisi `ws_outer_z`, kapı, lambalar). Tuzaklar (2026-11-29): (1) taban çizgisi tekerlek merkezinin altında olunca kemerler 180°'den büyük yay oluyor, küçültülmüş profil kendini kesip bütün EXACT boolean'ları gövdeyi silecek hâle getiriyordu; taban 0,40'ta, alt görünümü gri etekler veriyor. (2) Küçük yarıçaplı köşe içe büzülünce düğüm atıyor; arka alt köşe keskin. (3) Kapı kesicisi gövdenin alt kenarının altına uzanmalı. Profili değiştirince `profile_points()` kenarlarını çiftler hâlinde kesişim için test et ve gövdenin hacmini (`bmesh.calc_volume`) kontrol et.
- Kurye motosikleti (`make_moto.py` → `Moto.fbx`, 2026-12-07): 125 cc scooter (aks arası 1,30, tekerlek yarıçapı 0,27, sele 0,90, basamak 0,385), arka kutu ("SARI PAKET", kurgusal), plaka "01 KRY 07"; sürücü Quaternius CC0 gövdesi (`assets-staging/` gerekir; yoksa sürücüsüz yazar ve uyarır, bu yüzden `build_all.ps1`'de yok). Poz: `Driving_Loop` orta karesi, gövde öne eğik, Blender IK (bilek → tutamak, ayak bileği → basamak), sonra Armature uygulanır, Decimate 0,5, kemiğe göre renk. Unity'nin aradığı adlar: `Body`, `Handlebar` (origin dönme ekseninin üstünde; eksen `VehicleSpec.Moto.SteerAxis`), `Wheel_F`, `Wheel_R`, `Rider`, `RiderArms`, `Eye_Driver`. Ölçüleri değiştirirsen `VehicleSpec.Moto` (aks, tekerlek, sinyal, far, eksen) ve `Courier`'deki kutu noktası (`BoxPoint`) da değişir. Önizleme betiği yok; Unity'de `k10*` görüntülerine bak. Linux: `~/Applications/blender-4.5.15-linux-x64/blender -b --factory-startup --python-exit-code 1 --python blender/make_moto.py -- --blend blender/out/Moto.blend`.
- Şoför kolları (`make_driver_arms.py` → `DriverArms.fbx`, 2026-12-07): kaynağı CC0 hazır modeller (`assets-staging/`, git dışında; `docs/HAZIR_MODELLER.md`), bu yüzden `build_all.ps1` listesinde yok. Quaternius Universal Base Characters erkek gövdesi Universal Animation Library'nin `Driving_Loop` klibinin orta karesiyle pozlanır, poz dinlenme pozu yapılır (önce Armature değiştiricisi uygulanır), kol/el kemiklerine bağlı olmayan yüzler silinir, üst kol + ön kola 1,1 cm dışarıda gömlek kolu kopyası (`Sleeve`, bilekten 5 cm önce biter), altındaki deri silinir. Dışa aktarma iskeletle: `bake_space_transform=False` (iskelette deneysel), eksen dönüşümünü Unity yapar. Tuzak: `mesh.materials.clear()` bütün yüzleri 0. yuvaya sıfırlar; malzemeleri bmesh'i yazmadan önce ekle. Linux: `~/Applications/blender-4.5.15-linux-x64/blender -b --factory-startup --python-exit-code 1 --python blender/make_driver_arms.py -- --blend blender/out/DriverArms.blend`.
