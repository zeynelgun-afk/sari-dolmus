# Camiler (gerçek harita) — model, veri ve montaj

Kullanıcı isteği (2026-12-07): "gerçek haritada camiler vardı ama oyunda yok, oyuna gerçek haritada nerede cami varsa oyuna da ekleyelim."
Durum (2026-12-07): oyunda kurulu (`World/OsmExtras.cs`, yalnız tam mahalle; ayrıntı `unity/CLAUDE.md` → "Camiler, parklar, bahçe duvarları"). Yan dosya `tools/osm_mosques.py` ile üretilir; İşseverler Camii harita bina kesiminin dışında kaldığı için eklenmedi. Sokak kuralı: hiçbir parça şerit/kavşak/kaldırım bandına 0,3 m'den yakın olamaz (üretici denetler; Ali Öz ve Şükrübaba'nın OSM tabanı kaldırıma taşıyordu, kütle geri çekildi, Ali Öz'de şadırvana yer kalmadı).

## Veri
- Ham OSM'de (`data/osm/huzurevleri_tam.osm.json`) 15 cami var (`amenity=place_of_worship` + `religion=muslim`); 14'ü kapalı way, Ramazanoğlu Camii multipolygon relation.
- Oyun haritasında (`HuzurevleriTam.json`, sınır + 50 m) 7'si bina olarak duruyor, apartman bloğu gibi çiziliyor:

| bina indeksi | ad | OSM | `kind` | taban |
|---|---|---|---|---|
| 1 | Ali Öz Camii | way 366922204 | mosque | 974 m², ön girişte dar blok |
| 2 | Hacı Şevki Öztürk Cami | way 368894070 | mosque | 330 m² |
| 3 | Şükrübaba Camii | way 368894071 | mosque | 504 m² |
| 4 | İnce Camii | way 510934640 | mosque | 309 m² |
| 14 | Hacı Hasan Ilgın Camii | way 690457444 | mosque | 770 m², artı biçimli |
| 25 | Hacı Fehmi Dönmez Camii | way 846120517 | mosque | 237 m² |
| 34 | Fahri Şen Camii | way 1106592528 | **yes** (OSM'de `building=yes`) | 190 m²; yanında "Fahri Şen Camii Bahçesi" (alan 58, park) |

- İşseverler Camii (way 987944979, 437 m²) sınırdan 74,9 m uzakta: bina kesimi (50 m) dışında ama kenar duvarlarının (sınır + 95 m) içinde, 71495. Sokak'a 22 m. Yan dosyada `inMap:false`, `building:-1` olarak var. Çevresindeki binalar da kesildiği için boş arsada tek başına durur; konup konmayacağı entegrasyonda karar.
- Diğer 7'si (Nur, Nomanoğlu, Akşemsettin, Zeynel Abidin Üçgül, Süleyman Özkan, Kurttepe Mah., Ramazanoğlu) sınırdan 215–869 m uzakta: haritada yok, eklenmez.
- Minare: oyundaki 7 caminin hiçbirinde OSM'de ayrı minare yok. Güncel Overpass'ta (2026-12-07) yalnız Nomanoğlu (2) ve Ramazanoğlu (2) için `man_made=tower` + `tower:type=minaret` düğümü var, ikisi de harita dışında. İndirme sorgusu `node[man_made]` almıyordu. Minare sayısı ve yeri montaj kuralından gelir, gerçeğiyle karşılaştırılmadı.
- Avlu: OSM'de yalnız Fahri Şen'in bahçesi çizili. Diğerlerinde avlu ya da duvar verisi yok.
- Kıble: Adana (37,0411 K; 35,2812 D) → Kâbe büyük daire başlangıç açısı **164,58°** (kuzeyden saat yönünde). Oyun ekseninde (+x doğu, +z kuzey) birim vektör **(0,2659; −0,9640)**. Gerçek tabanların uzun ekseni kıbleye 1–7° yakın; Fahri Şen'de 13°, İnce Camii kare.

### Veri yolu (öneri: yan dosya)
- `Resources/Map/HuzurevleriTamCamiler.json`: `python3 tools/osm_mosques.py` üretir (ham OSM + oyun haritası; sokak bantları `tools/osm_clearance.py`).
- Ana harita JSON'una dokunulmaz, bina indeksleri ve bake girdisi değişmez.
- Biçim JsonUtility'ye uygun:

```
{ name, map, source, qibla, qiblaX, qiblaZ,
  mosques: [ { osm, name, building (indeks, -1 = haritada yok), inMap, check[x0,z0,x1,z1] (tabanın ilk iki köşesi: indeks doğru mu),
               area, fx, fz (mihrab yönü, birim), hallH, domeR, minarets, sadirvan (bool), pts (taban, x,z düz liste),
               parts: [ {p, x, y, z, yaw, sx, sy, sz, band} ],
               boxes: [ {kind: hall|annex|portico|minaret, x, z, yaw, sx, sz, h} ] } ] }
```

- Dönüştürücü yaması (isteğe bağlı): `tools/osm_convert.py`'de `amenity=place_of_worship` + `religion=muslim` olan binaya `kind="mosque"` yazılır.
  - Etkisi yalnız Fahri Şen'in `kind`'ı (indeks 34); bina sayısı ve sırası aynı, 1 km'lik dönüşüm yine `6a5e13ab…`.
  - Yan dosya kullanılırsa gerekmez.
  - Relation desteği bu harita için gereksiz (tek relation cami harita dışında). Eklenirse başka relation binalar da gelir ve bake girdisi değişir.

## Model: `blender/make_mosque.py` → `Resources/Models/Mosque.fbx`
- Linux'ta çalıştırma: `~/Applications/blender-4.5.15-linux-x64/blender -b --factory-startup --python-exit-code 1 --python blender/make_mosque.py -- [--blend <yol>]`.
- Parça başına bir mesh; ölçü sabitleri `blender/mosque_layout.py`'nin başında, iki betik aynı sayıları kullanıyor.
- Parça çerçevesi BuildingKit ile aynı: x duvar boyunca, +z (Blender +y) duvardan dışarı, y yukarı.

| parça | üçgen | çerçeve / ölçek |
|---|---|---|
| Mosque_Hall | 10 | 1×1×1 kutu, alt orta; ölçek (genişlik, yükseklik, derinlik). Salon, ek bloklar ve uzak revak kutusu |
| Mosque_Cornice | 26 | duvar tepesinde 1 m; x'te duvar boyu + 0,3. Korniş + 0,55 m korkuluk |
| Mosque_Plinth | 4 | 1 m taş taban bandı (0,75 m), x'te boy |
| Mosque_WallBay | 144 | 3,4 m bölme: altta parmaklıklı dikdörtgen pencere + çini kemer alınlığı, üstte sivri kemerli pencere (tepe 6,9 m; duvar ≥ 7,6 m) |
| Mosque_WallBayLow | 79 | yalnız alt kat (tepe 4,05 m; ek bloklar, revak arkası) |
| Mosque_Oculus | 82 | yuvarlak pencere, orijin merkezde; duvar ≥ 10 m ise her bölmenin üstüne, tepenin 1,9 m altına |
| Mosque_Door | 175 | taç kapı: sivri kemerli taş çerçeve, çift kanat ahşap kapı, çini alınlık, kitabe, mermer basamak (en yüksek nokta 4,93 m) |
| Mosque_Dome | 1.278 | birim yarıçap, düzgün ölçek = R. Sekizgen taban (1,12 R), 16 pencereli kasnak, kurşun kubbe; tepe 1,58 R (alem buraya) |
| Mosque_HalfDome | 393 | birim yarıçap; orijin çap çizgisinin ortası, +z'ye doğru şişer, arkasında ana kasnağa giren yarım tonoz |
| Mosque_Turret | 184 | köşe ağırlık kulesi, birim yarıçap (yükseklik 2,9) |
| Mosque_SmallDome | 164 | revak kubbeciği, birim yarıçap (tepe 1,25) |
| Mosque_Portico | 174 | bir revak bölmesi 4 × 5 × 6 m (tavan 6, çatı 6,35); orijin arkadaki duvar çizgisinde; ölçek (bölme/4, h/6, derinlik/5) |
| Mosque_PorticoEnd | 100 | revağın yan kemeri, x = 0 düzleminde (iki yüzlü); döşeme ve çatı ucunu kapatır |
| Mosque_Column | 60 | mermer sütun, ayağında orijin; yalnız y ölçeklenir |
| Mosque_Minaret | 769 | tek şerefe, 35,9 m (külah 34,05). Kürsü 2,9 × 7,4 m, kapısı +z'de; alemin hilali −z'ye (kıbleye) açık |
| Mosque_Minaret2 | 1.033 | iki şerefe, 47,45 m |
| Mosque_Sadirvan | 674 | sekizgen şadırvan, saçak yarıçapı 2,5 m, orijin merkezde |
| Mosque_Alem | 248 | 1,95 m; hilal +z'ye açık (kubbeye +z = kıble ile konur) |
| uzak: Mosque_Dome_Far / HalfDome_Far / Minaret_Far / Minaret2_Far | 106 / 44 / 100 / 144 | aynı çerçeve ve ölçek |

Montajın toplamı (önizleme betiği, yakın band 0 + 1):
- yakın görünüm: en küçük 7.004 (Fahri Şen), en büyük 14.493 üçgen (Ali Öz, 109 parça, 2 minare);
- uzak görünüm (band 0 + 2): 226–522 üçgen.

**Malzeme rolleri** (FBX malzeme adı; Unity kendi malzemesini koyar, FBX rengi yalnız önizleme için):

| rol | ne | önizleme rengi |
|---|---|---|
| `MWall` | sıva/taş gövde | krem `EDE4D3` |
| `MTrim` | kesme taş söve, korniş | `CDBE9C` |
| `MAccent` | çini alınlık, kitabe | firuze `2E7A86` |
| `MLead` | kurşun kubbe ve külah | `8C979F`, metalik |
| `MRoof` | düz çatı | `A9A59D` |
| `KPane` | cam | `3D5566` |
| `MWood` | kapı | `5B3A22` |
| `MGold` | alem, musluk | `D8B13C`, metal |
| `MMarble` | döşeme, sütun, şadırvan | `F1EEE7` |
| `MIron` | parmaklık | `2A2C2F` |

- Cam rolü bilerek `KPane`: `Kit` bu rolü tanıyor, pencere başına gece ışığı (`Kit.Add(lit:)`) kod değişmeden çalışır.
- Hiçbir malzeme adında "glass" geçmiyor; `ModelImportRules` "glass" geçen malzemeyi saydam yapar.
- `MWall` için düz sıva malzemesi verilmeli. Binaların boyalı pencereli cephe dokusu uygun değil: hall kutusunun UV'si metre/3,6 birim kutu üzerinde, ölçekle gerilir.
- Düz yüzeyler düz gölgeli. Kubbe, sütun ve alem toplarının köşeleri ortak ve FBX normalleri yumuşak; `importNormals = Import` bunları korur.

## Montaj kuralı (`blender/mosque_layout.py` → `layout(poly, qibla, key, free)`)
Unity bu kuralı yeniden yazmak zorunda değil: yan dosya her parçanın yerini, açısını ve ölçeğini taşır. Kural (değiştirmek isteyen için):
1. **Çerçeve:** tabanın en küçük alanlı dikdörtgeni; dört eksen yönünden kıbleye en yakını `f` (mihrap yönü), `s = Right(f)`. Yerel koordinat a (f boyunca), b (s boyunca).
2. **Parçalama:** taban (a, b) ızgarasına bölünür (1,2 m'den yakın kenarlar birleştirilir). En büyük ve en kareye yakın iç dikdörtgen (alan × kısa/uzun) **salon**, kalanlar **ek blok** olur (1,2 m'den dar parçalar atılır).
3. **Son cemaat yeri:**
   - Salonun önünde (−f) ≥ 7 m genişlik ve ≥ 3,5 m derinlikte ek blok varsa, onun önündeki en çok 6 m'si revak olur; kalan kısmı ek blok kalır (Ali Öz, Hacı Hasan Ilgın).
   - Yoksa ve salon ≥ 14 m derinse revak salonun önünden kesilir: derinlik 0,2 × D, 4–6 m arası.
4. **Yükseklik:** salon H = 3,5 + 0,3 × kısa kenar (7,6–12 m arası); ek blok 0,62 H (5,6–7 m arası).
5. **Minare:**
   - Taban ≥ 650 m² ise 2 adet ve `Mosque_Minaret2`, değilse 1 adet `Mosque_Minaret`. Tek minarenin yanı OSM kimliğinden hash ile seçilir.
   - Yeri salonun ön köşeleri: 2,9 m'lik kürsü tabanın içinde kalıyorsa köşenin önüne konur, kalmıyorsa salonun köşesine gömülür.
   - Kürsü kapısı girişe (−f) bakar.
6. **Salon duvarları:**
   - Her kenarın açık kalan kısmında 3,4 m aralıkla ortalanmış `Mosque_WallBay`; H ≥ 10 ise her bölmenin üstüne ayrıca `Mosque_Oculus`.
   - Ek blok, revak ya da minareyle örtülen aralıklara pencere konmaz.
   - Her kenara `Mosque_Plinth` ve tepeye `Mosque_Cornice`.
   - Ek bloklar: `Mosque_Hall` kutusu (yükseklik Ha), açık kenarlarda `Mosque_WallBayLow`, korniş ve taban bandı.
7. **Revak:**
   - Minare kürsüsünün kapladığı yer revaktan çıkarılır.
   - Bölme sayısı n = genişlik / 4,2 yuvarlanır (en az 2; bölme ≥ 3 m), bölme genişliği bw.
   - Yükseklik h = 6 × bw / 4; 5,2–7,2 m arası, en çok H − 1, arkasında ek blok varsa en çok Ha − 0,3.
   - Her bölmeye `Mosque_Portico` (ölçek bw/4, h/6, P/5) ve üstüne `Mosque_SmallDome` (yarıçap 0,42 × min(bw, P), y = 6,35 × h/6).
   - n + 1 `Mosque_Column` ön sütun çizgisinde (arka çizgiden 4,7 × P/5), iki uçta `Mosque_PorticoEnd`.
   - Arka duvarda kapı bölmesi dışında `Mosque_WallBayLow`.
   - Uzak band için revak hacmi bir `Mosque_Hall` kutusu (band 2).
8. **Kapı:** revağın arka çizgisinin ortası; revak yoksa salonun ön duvarı. `Mosque_Door` +z = −f.
9. **Kubbeler:**
   - Ana kubbe: R = 0,36 × kısa kenar (3,2–10 m arası), salon ortasında, y = H. Alem y = H + 1,58 R'de, ölçeği R/6 (0,7–1,4).
   - Köşe kuleleri: merkezden ±1,08 R köşegenlerde, ölçek 0,16 R (0,6–1,4).
   - Yarım kubbe: salon uzun/kısa ≥ 1,12 ise ve yer varsa, uzun eksenin iki ucuna. Merkezden 0,92 R uzakta, yarıçap min(0,5 R; L/2 − 0,92 R − 0,4), en az 1,6 m.
10. **Şadırvan:**
    - Aday yerler sırasıyla: girişin 5,5 m önü, 7,5 m önü, salonun iki yanı (5,5 m).
    - Koşul: `free(x, z, 3)`. Diğer binalara 0,8 m, yol şeridi + park şeridi + 3 m'ye girmemeli; harita sınırı + 50 m içinde kalmalı.
    - Sonuç: 8 camiden 7'sine kondu (İşseverler'de yer yok).
11. **Kutular (`boxes`):** salon, ek bloklar, revak (yükseklik 6,35 × h/6), minare (2,9 × 2,9 × tam boy). Çarpışma kutusu ve bake/uzak band için.

## Unity entegrasyonu (önerilen adımlar)
1. `Editor/BatchTools.cs` → `ModelImportRules`: `isReadable` listesine `"Mosque"` ekle, `GetVersion()` 5 → 6.
2. `OsmCity` (yalnız `HuzurevleriTam` / `Game.OsmBig`):
   - `Resources/Map/HuzurevleriTamCamiler.json`'u `JsonUtility` ile oku.
   - `building ≥ 0` olan caminin `check` köşesi `Map.buildings[building].pts` ile tutuyorsa `Building(bi, …)` o binayı kurmasın: kabuk, cephe, çatı eşyası, ad levhası çıkmaz.
   - `BuildingPolys` / `buildingGrid` kaydı tutulmalı. Yayalar, park şeridi kontrolü ve `BlocksLanes` aynı tabanı görmeye devam eder.
3. Parçaları kur: `var kit = Kit.Load("Mosque")`. Her `part` için:
   `kit.Add(band==1 ? nearBatch : band==2 ? farBatch : batch, p, Matrix4x4.TRS(new Vector3(x, y, z), Quaternion.Euler(0, yaw, 0), new Vector3(sx, sy, sz)), camiPal, castFor: …)`.
   - Gölge düşürsün: `Mosque_Hall`, `Dome*`, `HalfDome*`, `Minaret*`, `Portico`, `Turret`, `SmallDome`, `Sadirvan`.
   - Gölge düşürmesin: pencere bölmeleri, kapı, korniş, taban bandı, alem.
4. Palet: `MWall` düz krem sıva (bina malzemelerinden ayrı), `MTrim` kum taşı, `MLead` gri-mavi metalik (düşük pürüzlülük), `KPane` → `OsmCity.Glass(hex)`. Ayrıca `MAccent`, `MWood`, `MGold` (metalik), `MMarble`, `MRoof`, `MIron`.
5. Çarpışma: her `boxes` kaydı için bir `BoxCollider` (`BuildingLayer`): merkez (x, h/2, z), boyut (sx, h, sz), `Quaternion.Euler(0, yaw, 0)`. Şadırvan için `CamObstacles` ya da küçük bir silindir.
6. **Bake:** `OsmBake` oyun dışı (`!isPlaying`) kurulumda kit yüklemiyor. Camilerin APV'ye girmesi için bake'te en az band 0 ve band 2 parçaları kurulmalı. `Kit.Load` editörde de çalışır; `Resources.Load` yeterli.
   - Aksi halde eski apartman bloğunun gölgesi ve ışığı kalır.
   - Binalar değiştiği için bake tekrar alınmalı (tam mahalle ~51 dk, `-force-vulkan`).
7. Ad levhası isteğe bağlı: `NameSign` revak alnına (h − 0,3), caminin adıyla.
8. Avlu duvarı: `GardenKit` (bkz. `docs/BAHCE_DUVARI.md`) ile taban çevresinde 4–6 m dışarıdan çizilebilir.
   - Kapı girişin (−f) önüne; yol tarafında kaldırıma kadar.
   - Fahri Şen'de bahçe alanı (58) varsa onun kenarı kullanılabilir.

## Önizleme
- Komut: `blender -b <Mosque.blend> --python blender/tools/mosque_preview.py -- <MUTLAK_önek> [footprints.json] [görüşler]`.
- Görüşler: `front`, `back`, `aerial`, `top`, `street`, `porch`, `corner`.
- Yan dosyayla aynı montajı (`mosque_layout.layout`) Blender'da kurar ve PNG yazar.
- Varsayılan tabanlar 14×14, 16×20, 22×28 m.

Denenmeyenler:
- Unity'de içe aktarma (eksen, normal, okunabilirlik) ve `Kit` ile birleşik mesh.
- Gece ışığı.
- Oyun kamerasından görünüm ve performans.
- Gerçek camilerin minare sayısı ve yerleri.
