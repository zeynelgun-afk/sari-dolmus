# Apartman bahçe duvarı takımı

Kullanıcının sözü (2026-12-07): "apartmanlara bahçe duvarları yapsak nasıl olur?" (onaylandı).
Durum (2026-12-07): oyunda kurulu (`World/OsmExtras.cs`; `unity/CLAUDE.md` → "Camiler, parklar, bahçe duvarları"). Madde 7'deki komşu arası orta çizgi duvarı yerine parça uçlarında binaya doğru en çok 4 m'lik kol var.

## Veri (oyun haritası `HuzurevleriTam.json`)
Döküm: scratchpad `bahce/bahce_dump.py` → `bahce_dokum.json` (bina başına sokak cepheleri, boşluk, yol, dükkân, komşu boşluğu).

Ölçüm yöntemi:
- Sokağa bakan cephe: `OsmCity.FacesStreet` ile aynı. Cephe ortasından 9 m dışarıdaki noktaya en yakın yol, 24 m içinde ve önde (> 2 m).
- Boşluk: cephe boyunca metre metre, en yakın yol ekseninden (yarım şerit genişliği + park şeridi + `SW` 2,8 m kaldırım) kaldırımın dış kenarına kalan mesafe; cephe başına medyanı alındı.
- Yol genişliği `RoadNet` kuralıyla: şerit 3,2 m, + 0,6; çift yönlü ara sokakta iki yanda 2,2 m park şeridi.

Sonuçlar:
- Apartman türü bina (`kind` yes/residential/apartments, ≥ 60 m²): **1.122**; en az bir sokak cephesi olan **1.065**.
- En iyi sokak cephesindeki bahçe payı:
  - ≥ 1,5 m: 1.051 (%99)
  - **≥ 3 m: 1.037 (%97)**
  - **≥ 5 m: 983 (%92)**
  - ≥ 8 m: 849 (%80)
- Sokak cepheleri (3.782 duvar, 46,7 km) boşluğa göre (çeyrekler 3,0 / 6,8 / 10,4 m):

| boşluk | duvar | cephe boyu |
|---|---|---|
| < 0 (bina kaldırıma taşıyor) | 361 | 4,6 km |
| 0–1,5 m | 259 | 3,2 km |
| 1,5–3 m | 314 | 3,9 km |
| 3–5 m | 500 | 5,7 km |
| 5–8 m | 781 | 9,1 km |
| ≥ 8 m | 1.567 | 20,2 km |

- Dükkân: haritadaki gerçek dükkân noktaları yalnız 76 sokak cephesinin önünde.
  - Oyun ana yollarda (primary/secondary/tertiary/trunk) zemin katı hep dükkân yapıyor, diğer sokak cephelerinin ~%30'unda da (`OsmCity.Facade` → `street`).
  - Ana yol cephesi: 543.
- En yakın komşu binaya boşluk:

| boşluk | bina |
|---|---|
| < 1 m (bitişik) | 25 |
| 1–3 m | 43 |
| 3–6 m | 36 |
| 6–10 m | 212 |
| ≥ 10 m | 806 |

  Bloklar çoğunlukla ayrık; araları bahçe.
- OSM'de duvar ve çit neredeyse yok: bölgede `barrier=wall` 3, `fence` 5, `gate` 1. Duvarlar **kuralla** çizilecek.

## Model: `blender/make_garden_kit.py` → `Resources/Models/GardenKit.fbx`
- Linux'ta çalıştırma: `~/Applications/blender-4.5.15-linux-x64/blender -b --factory-startup --python-exit-code 1 --python blender/make_garden_kit.py -- [--blend <yol>]`.
- Parça çerçevesi:
  - x duvar boyunca, +z (Blender +y) sokağa doğru, y yukarı.
  - Orijin yerde, duvarın orta çizgisinin ortasında; duvar 0,2 m kalın.
- Bölmeler 2 m (x −1..1). x'te 1,5–2,5 m arası ölçeklenebilir: yalnız parmaklık aralığı değişir, korniş ve kalınlık bozulmaz.
- Bölmelerin uç yüzü yok: bir sıra her zaman baba, kapı direği ya da bina duvarıyla başlar ve biter.

| parça | üçgen | ölçü |
|---|---|---|
| Garden_WallRail (a) | 84 | 0,6 m sıvalı duvar + harpuşta + demir parmaklık (13 çubuk), toplam 1,5 m |
| Garden_WallStone (b) | 114 | 0,75 m taş kaplı duvar + düz taş kapak + mızrak uçlu ferforje, 1,7 m |
| Garden_WallSolid (c) | 20 | 1,6 m dolu sıvalı duvar, 0,3 m taş taban bandı, harpuşta |
| Garden_WallLow (d) | 16 | 0,5 m alçak duvar + harpuşta |
| Garden_Pier / Garden_PierStone | 24 | baba 0,4 × 0,4 × 1,6 m + piramit harpuşta (1,87 m); sıvalı ya da taş |
| Garden_PierLow | 24 | 0,65 m baba (alçak duvar için) |
| Garden_Gate | 78 | yaya kapısı, tek kanat 1,1 m × 1,5 m; menteşe x = −0,55, mandal sağda |
| Garden_GateCar | 152 | araç kapısı, çift kanat 3 m × 1,6 m, alt yarısı dolu |
| Garden_Hedge | 18 | çit bitkisi 2 m × 0,6 × 0,9 m, yuvarlak üst, uçları kapalı |
| Garden_Flowerbed | 180 | çiçek tarhı 1,5 × 0,6 m, taş kenar + 6 bitki |
| Garden_NamePlate | 10 | apartman adı levhası 0,6 × 0,35 m; arkası y = 0'da, yazı Unity'nin TextMesh'iyle 0,032 önüne |

**Roller:**
- `GPaint`: sıva; binanın kendi sıva rengi verilebilir.
- `GStone` (taş kaplama, kenar), `GCoping` (harpuşta, baba başlığı), `GIron` (koyu demir), `GLeaf` (yaprak), `GFlower`, `GSoil`, `GPlate` (levha zemini, mavi).

## Yerleşim kuralı (öneri)
Tohum `MatLib.Hash(bina indeksi, kenar, sabit)`.
1. **Hangi bina:**
   - `Kind.Housing`, kit kullanan bina (≥ 60 m², küçük değil).
   - Market ve okul hariç. Okul için (c) dolu duvar ayrıca düşünülebilir.
2. **Hangi cephe:**
   - `FacesStreet` doğru olan ve zemin katı dükkân olmayan cephe. Dükkânlı cephenin (`Facade` içindeki `street` kararı: gerçek dükkân ya da hash dükkânı, ana yolda her zaman) önü açık kalır.
   - Boşluk (cephe ↔ kaldırım dış kenarı) ≥ 1,5 m olmalı.
3. **Duvar çizgisi:**
   - Yola paralel, kaldırımın dış kenarından 0,2 m içeride (yol ekseninden yarım genişlik + 2,8 + 0,3 m). Cepheye değil yola paralel olduğu için çarpık bloklarda da kaldırım boyunca düz gider.
   - Boyu: cephenin bu çizgiye izdüşümü, iki yanda komşuya olan boşluğun yarısı kadar (en çok 3 m) uzatılır.
   - Kavşak köşesinde kaldırım dönmeye başlamadan 2 m önce biter.
   - Başka bir binaya ya da yola değerse kesilir.
4. **Tip** (boşluğa ve hash'e göre):
   - 1,5–3 m: (d) alçak duvar + arkasında çit bitkisi (%60) ya da (a) (%40).
   - 3–8 m: (a) %45, (b) %25, (c) %15, (d) + çit bitkisi %15.
   - ≥ 8 m (site bahçesi): (a) ya da (b). Cephe ≥ 12 m ve boşluk ≥ 5 m ise girişten uzakta bir `Garden_GateCar`.
   - Bir binanın bütün duvarları aynı tip olur.
5. **Bölme ve baba:**
   - Sıra uzunluğu L için n = round(L / 2) bölme, her biri L / n uzunlukta (ölçek x = L / n / 2).
   - (a) ve (b): her ekte baba (geleneksel baba–bölme–baba). (c) ve (d): uçlarda ve ~6 m'de bir.
   - Sıra < 0,6 m ise çizilmez.
6. **Kapılar:**
   - Apartman kapısı (`G_Entrance` bölmesi) varsa onun duvar çizgisine izdüşümüne `Garden_Gate`, iki yanında baba.
   - Sağdaki babanın sokak yüzüne `Garden_NamePlate`; binanın `name`'i (site adı) varsa yazılır.
   - Kapıdan apartman kapısına yürüme yolu isteğe bağlı (taş döşeme şeridi, kod).
7. **Yan duvar:** komşuyla boşluk 3–10 m ise sokak duvarından bina cephe çizgisine kadar, iki binanın orta çizgisinde (d) alçak duvar.
8. **Süs:** (d) duvarların 0,55 m arkasına `Garden_Hedge`; geniş bahçelerde (≥ 5 m) hash ile 1–2 `Garden_Flowerbed`.
9. **Bant ve maliyet:**
   - Yakın bant (kit, `LazyCells`); uzakta (c)/(d) için tek kutu ya da hiçbir şey.
   - Kaba tahmin: ≥ 1,5 m boşluklu sokak cephesi ~39 km. Komşu payıyla ~20 bin bölme ve ~10 bin baba → haritanın tamamında ~1,5–2 M üçgen. Yalnız 90 m içindeki hücreler kurulur; yakın görünümde kabaca 300–600 bölme.
   - Yayalar ve kamera için çarpışma: sıra başına tek ince kutu; kapılar açık bırakılabilir.

## Cami avlusu
Aynı takım kullanılır (`docs/CAMI_MODELI.md` → "Unity entegrasyonu", madde 8):
- Taban çevresinde 4–6 m dışarıda (b) taş + ferforje ya da (a).
- Giriş (−kıble) tarafında revağın önüne `Garden_GateCar` ya da iki `Garden_Gate`.
- Yola bakan kenarda kaldırımın dış kenarına kadar.

## Önizleme
- Komut: `blender -b <GardenKit.blend> --python blender/tools/kit_preview.py -- <MUTLAK_önek> garden`.
- Sahne: üç blok, kaldırım, (a), (b), (c), (d) sıraları, kapılar, çit bitkisi, tarh.
- `wall_run()` 5. ve 6. maddeyi uygular. Görüntüler: `_street`, `_eye`, `_right`.

Denenmeyenler: Unity'de içe aktarma (`ModelImportRules` `isReadable` listesine `GardenKit` eklenmeli, sürüm artırılmalı), gerçek haritada yerleşim, yaya yolu ile çakışma, performans.
