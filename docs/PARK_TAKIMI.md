# Çocuk parkı ve spor sahası takımı

Kullanıcının sözü (2026-12-07): "çocuk park alanları da sadece yeşil boş alan olarak duruyor".
Durum (2026-12-07): oyunda kurulu (`World/OsmExtras.cs`; `unity/CLAUDE.md` → "Camiler, parklar, bahçe duvarları"). Saha türü şekilden seçilir (oyun JSON'unda `sport` yok).

## Veri (oyun haritası `HuzurevleriTam.json` → `areas`)
Döküm: scratchpad `park/park_dump.py` → `park_dokum.json`. Her alan için: indeks, OSM way, etiketler, merkez, alan, en dar ve uzun kenar (en küçük dikdörtgen), içindeki noktalar.
- **playground: 8.** Alan medyanı 121 m² (40–830), en dar genişlik medyanı 10,1 m. Hepsi yalnız `leisure=playground`; isim, yüzey ya da alet etiketi yok.
  - Alanlar: #6 508 m² (21×27), #9 93, #16 121, #19 71, #36 77, #38 40 (5,5×9), #45 830 (33×35), #150 143.
  - 6'sı bir park alanının içinde: park #8 → #9, #15 → #16, #33 → #45, #37 → #38, #43 → #36, #149 → #150 (+ saha #151).
- **pitch: 10.**
  - Halı saha (`sport=soccer`): #53 952 m² (24×39), #67 778 m² (24×34; içinde bir `barrier=wall`).
  - Etiketsiz, halı saha boyutunda: #119 957 m² (24×41), #120 960 m² (23×41).
  - `sport=tennis`: #68 389 m² (16×25), #70 414 m² (15×29).
  - #60 "Site Basketbol Sahası": `basketball;soccer`, `surface=artificial_turf`, 114 m² (7,3×15,9).
  - `sport=chess`: #69 7 m², #71 29 m² (taş satranç masası).
  - #151 36 m² (3×11,5), etiketsiz.
- **park: 57.** Alan medyanı 1.470 m² (16–18.162), en dar genişlik medyanı 30,8 m.
  - Boy dağılımı: < 300 m² 7, 300–1.000 m² 8, 1.000–3.000 m² 24, 3.000–10.000 m² 15, ≥ 10.000 m² 3.
  - 13'ünün adı var, 3'ü "… Çocuk Parkı".
  - #23'te koşu yolu (`leisure=track`, `sport=running`) var.
- **OSM'de alet ve donatı:**
  - Oyun aleti düğümü (`playground=*`) bölgede hiç yok.
  - `leisure=fitness_station` 2 alan; `amenity=bench` 12 nokta (3'ü park #149'da); `waste_basket` 5, `drinking_water` 5, `fountain` 1.
  - Kaynak: Overpass, 2026-12-07, scratchpad `park/ek.json`. İlk indirmede bunlar yoktu.
  - Sonuç: aletler ve donatı **kuralla** yerleştirilecek.

## Model: `blender/make_park_kit.py` → `Resources/Models/ParkKit.fbx`
- Linux'ta çalıştırma: `~/Applications/blender-4.5.15-linux-x64/blender -b --factory-startup --python-exit-code 1 --python blender/make_park_kit.py -- [--blend <yol>]`.
- Parça çerçevesi: orijin yerde, parçanın ortasında; +z (Blender +y) önü, x sağı.
- UV metre başına 1 (`KitMesh(uv_m=1)`): file ve tel örgü dokusu metre başına döşenir.

| parça | üçgen | ölçü / not |
|---|---|---|
| Park_PlayTower | 200 | kule (platform 1,2 m, çatı tepesi 3,15 m) + kaydırak (+x, çıkış x 3,6) + merdiven (−x, x −1,55). Taban ~5,2 × 1,7 m |
| Park_Swing | 148 | ikili salıncak, A ayaklar x ±1,6, kiriş 2,35 m, oturak 0,45 m. Taban 3,4 × 1,8 m |
| Park_Seesaw | 106 | tahterevalli 3 m (x boyunca) |
| Park_SpringRider | 210 | yaylı at, +z'ye bakar, 0,6 × 0,9 m |
| Park_Roundabout | 142 | dönence, çap 1,8 m |
| Park_Tile | 10 | kauçuk zemin 1 × 1 m, 3 cm; x/z'de ölçeklenir |
| Park_Sandpit | 42 | kum havuzu 1 × 1 m birim; ahşap kenar ölçekle kalınlaşır, 2–4 m'de uygun |
| Park_Fence | 54 | alçak renkli çit 2 m (x −1..1), 0,95 m; yalnız x = −1'de direk, iki yüzlü düz çıtalar |
| Park_FencePost | 10 | sıranın son direği |
| Park_FenceGate | 68 | 1,2 m çit kapısı (iki direkli) |
| Park_Bench | 104 | bank 1,8 m, beton ayak + ahşap; oturan +z'ye bakar |
| Park_Bin | 60 | direkte çöp kovası |
| Park_Lamp | 86 | alçak park lambası 3,5 m; `PLamp` gece yanar |
| Park_FitWalker | 86 | açık hava yürüyüş aleti |
| Park_FitBars | 120 | barfiks + paralel bar, x 0..1,5 |
| Park_Goal | 108 | halı saha kalesi 3 × 2 m, file 1 m derin; ağız +z'ye |
| Park_Hoop | 154 | basket potası: direk −z'de 1,2 m, çember +z'de, 3,05 m |
| Park_WireFence | 36 | saha tel çiti 3 m × 3 m; x = −1,5'te direk; `PNet` iki yüzlü |
| Park_WireGate | 80 | tel çitte 1,2 m kapı |
| Park_WirePost | 16 | son direk |
| Park_Line | 2 | saha çizgisi 1 × 1 m birim (x boy, z genişlik 0,08), yerden 6 mm |
| Park_Court | 10 | saha zemini 1 × 1 m birim, 2 cm |

**Roller:**
- `PPaintA` / `PPaintB` / `PPaintC` / `PPaintD`: boyalı metal ve plastik. Önizlemede kırmızı, sarı, mavi, yeşil; Unity parka göre `Hash` ile karıştırabilir.
- `PPlastic` (kaydırak), `PSteel` (galvaniz), `PWhite` (kale, pano), `PDark` (oturak, lastik), `PWood`, `PConcrete`, `PSand`.
- `PRubber` (kauçuk zemin), `PCourt` (saha zemini: halı saha yeşil, tenis akrilik mavi-yeşil).
- `PNet`: file ve tel örgü. Unity'de alfa kesmeli, kodla üretilen eşkenar dörtgen ızgara dokusu; metre başına ~10 göz. Önizlemede `kit_preview.py` → `net_preview()` aynısını yapıyor.
- `PLine` (beyaz çizgi), `PLamp` (emisyonlu cam).

## Yerleşim kuralı (öneri)
Tohum `MatLib.Hash(alan indeksi, k, sabit)`, `Rng`'ye dokunulmaz. Hepsi detay katmanında ve yakın bantta; uzakta yalnız zemin rengi kalır.

1. **Oyun alanı (playground poligonu ya da parktan türetilen alan):**
   - Zemin: poligonun tamamı kauçuk. Dikdörtgen değilse `Park_Tile` yerine poligonu üçgenleyip `PRubber` malzemesiyle çiz.
   - Çevre: kenarlar boyunca `Park_Fence` (n = round(kenar / 2), ölçek kenar / n / 2) ve köşelerde `Park_FencePost`.
   - Kapı: yola ya da yürüme yoluna en yakın kenarın ortasına `Park_FenceGate`.
   - Aletler alan büyüklüğüne göre (çitten en az 1,5 m güvenlik payı; aletler arası ≥ 2 m):
     - < 60 m²: 2 yaylı + 1 bank (çit yok).
     - 60–150 m²: kule ya da salıncak (hash) + 2 yaylı + tahterevalli.
     - 150–500 m²: kule + salıncak + tahterevalli + dönence + 2 yaylı + kum havuzu.
     - > 500 m²: hepsi, ikinci salıncak; çitin dışında 2–3 spor aleti.
   - Çitin dışında giriş tarafına 2–3 `Park_Bench` (oyun alanına bakan), her iki bankın yanında bir `Park_Bin`, köşelerde `Park_Lamp`.
2. **Park (içinde oyun alanı yoksa):**
   - Alan ≥ 1.000 m² ve en dar ≥ 15 m ise, ya da adında "Çocuk Parkı" geçiyorsa: yola en yakın kenara yakın, ağaçsız bir yerde 12 × 10 m'lik sanal oyun alanı kur (1. madde, 150 m²'lik grup).
   - Kenar halkası boyunca (kenardan 3 m içeride) 12–15 m'de bir bank (içe bakar), her ikincisinin yanında kova; 20–25 m'de bir park lambası.
   - Alan ≥ 3.000 m² ise 3–4 spor aleti (yürüyüş ×2, barfiks).
   - Ağaçlar OSM'den geliyor; alet konacak noktada ağaç varsa atla.
3. **Saha:**
   - soccer (ve etiketsiz ≥ 700 m², oranı 1,4–1,9 olanlar):
     - `Park_Court` (yeşil), çizgiler (kenar, orta çizgi), iki kale uzun eksenin uçlarında içe bakar.
     - Çevreye 1 m dışarıda `Park_WireFence`, yola yakın uzun kenarda `Park_WireGate`.
   - tennis: `Park_Court` (mavi-yeşil) + çizgiler + tel çit. File parçası yok; `Park_WireFence` y'de 1/3 ölçekle file gibi kullanılabilir (denenmedi).
   - basketball (#60): iki uçta `Park_Hoop`, içe bakar; soccer da yazdığı için küçük kaleler isteğe bağlı.
   - chess (#69, #71) ve #151: atla ya da 1–2 bank.
4. **Maliyet:**
   - Önizlemedeki 18 × 14 m oyun alanı (çit, 9 alet, 3 bank, 2 kova, 3 lamba, 3 spor aleti) ~3,8 bin üçgen; bunun 1,7 bini çit.
   - 18 × 30 m halı saha (tel çit, 2 kale, çizgiler) ~1,6 bin.
   - Haritanın tamamı kabaca: 8 oyun alanı + ~20 sanal oyun alanı + 10 saha + 57 parkın bankları → ~150–200 bin üçgen; yakın bantla yalnız çevredekiler kurulur.

## Önizleme
- Komut: `blender -b <ParkKit.blend> --python blender/tools/kit_preview.py -- <MUTLAK_önek> park`.
- Görüntüler: `_playground`, `_playground_eye`, `_pitch`.

Denenmeyenler: Unity'de içe aktarma (`ModelImportRules` `isReadable` listesine `ParkKit` eklenmeli, sürüm artırılmalı), `PNet` alfa dokusu, gece lambası, çarpışma.
