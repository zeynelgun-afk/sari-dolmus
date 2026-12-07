# Gerçek harita: Adana, Çukurova, Huzurevleri Mahallesi (OpenStreetMap)

Kullanıcı isteği (2026-11-28): "Adana Çukurova ilçesi Huzurevleri mahallesi olsun, ona göre de dolmuş hat ve isimleri."

## Kaynak ve lisans
- **Veri:** OpenStreetMap, Overpass API ile tek seferlik indirildi (2026-11-28).
- **Lisans:** ODbL 1.0.
  - Oyunda ve README'de "© OpenStreetMap katkıda bulunanlar" atfı zorunlu.
  - Türetilmiş veritabanı (`Assets/Resources/Map/*.json`) aynı lisansla paylaşılır; repo zaten açık.
  - Ayrıntı: https://www.openstreetmap.org/copyright
- **Bölge:** mahalle sınırı OSM relation 13103840; kutusu 37.0272–37.0550 K, 35.2710–35.2915 D, yani 1,8 × 3,1 km.
  - Oyun için merkez (37.03815, 35.27892) çevresinde ~600 × 620 m'lik çekirdek alındı.
  - İndirme kutusu: `37.035346,35.275416,37.040946,35.282416`.
  - Ham veri `data/osm/huzurevleri.osm.json` (7852 öğe).
- Google Maps verisi kullanılmadı: kullanım şartları veriyi indirip başka haritaya dönüştürmeyi yasaklıyor.

## Bölgede neler var (ham veriden)
- **Yollar:**
  - 80. Yıl Caddesi: secondary, tek yönlü, 2 şerit; iki yönlü bulvarın iki kolu.
  - İsmet Atlı Caddesi ve Şehit Jandarma Sefa İzbudak Sokak: secondary.
  - 45 residential sokak (771xx numaralı), 77 footway.
- **Diğer öğeler:**
  - 189 bina; kat bilgisi neredeyse hiç yok, Adana'daki tipik 6–12 katlı apartmanlar `Hash` ile seçiliyor.
  - 8 trafik ışığı, 41 yaya geçidi, 2 otobüs durağı.
  - 13 dükkân (marka adları oyunda kullanılmaz; tür adına çevrilir: MARKET, BAKKAL, PASTANE…).
  - 12 park, 15 çim alan, oyun alanları.
- **Otobüs hatları:** 151, 153 (Şambayadı–Balcalı), 7/C.

## Dolmuş hattı
Bölgeden geçen gerçek dolmuş hattı **İTİMAT 4**. Güzergâh: Çarşı – Tellidere – Huzurevi – Esentepe – Kurttepe. İşletmeci Adana S.S. Minibüs Kooperatifleri. Yakın duraklar: 80. Yıl Bulvarı, Alparslan Türkeş Bulvarı, Kasım Ener Bulvarı, Huzurevleri 77060. Sokak. Kaynaklar:
- [Moovit: Huzurevleri 77060. Sokak durağı](https://moovitapp.com/index/tr/toplu_ta%C5%9F%C4%B1ma-Huzurevleri_77060_Sokak_12-Adana-stop_34096446-4586)
- [Moovit: İTİMAT1](https://moovitapp.com/index/en/public_transit-line-%C4%B0t%C4%B0mat1-Adana-4586-1029535-95796934-1)
- [Moovit: Adana minibüs kooperatifleri](https://moovitapp.com/index/en/public_transit-lines-Adana-4586-1029535)
- [Hareket Saati: Adana dolmuş saatleri](https://hareketsaati.com/adana-dolmus-saatleri/)
- [icramuduru: Adana dolmuş saatleri 2025](https://icramuduru.com/adana-dolmus-saatleri-2025-guncel-guzergah-ve-ucret-bilgileri/)

Kaynaklar eski olabilir (Moovit sayfaları 1,5–4 yıllık). Oyunda tabela "İTİMAT 4 · ÇARŞI – HUZUREVLERİ – KURTTEPE".

## Mimari
1. **`tools/osm-convert.ps1`:**
   - Ham Overpass JSON'unu yerel metrelere çevirir: x doğu, z kuzey; merkez kutunun ortası; eşdikdörtgen izdüşüm.
   - Oyunun okuyacağı sade bir JSON yazar: `Assets/Resources/Map/Huzurevleri.json`.
   - İçerik: yol düğümleri ve yollar (düğüm dizisi, tür, şerit, tek yön, ad), bina poligonları, alanlar, ağaçlar, ışıklar, geçitler, duraklar, dükkân türleri.
2. **`Core/RoadNet.cs`:**
   - Yol grafiği: düğümler (kavşak / uç) ve kenarlar (çoklu nokta).
   - Her yön için şerit yolu ve kavşakta dönüş eğrisi.
   - En yakın kenar sorgusu.
3. **`World/OsmCity.cs`:**
   - Yol şeritlerinden asfalt mesh, kavşak dolgusu, kaldırım taşı, yol çizgileri, yaya geçitleri.
   - Poligon binalar: kenar başına cephe; zemin kat dükkân bandı yola bakan kenarlarda, katlarda pencere/balkon, çatı.
   - Park ve çim alanlar, ağaçlar, lambalar.
   - Duvar çarpıştırıcıları.
   - `CityBuilder.ShopSigns` / `Balconies` listelerini doldurur; `FacadeLife` aynen çalışır.
4. **Trafik:** araçlar şerit yollarında IDM ile; kavşakta rastgele çıkış (tek yön kuralına uyar). OSM ışıklı düğümlerde iki fazlı sinyal. Harita kenarından çıkan araç başka bir giriş kenarından yeniden girer.
5. **Yayalar:** kaldırım çizgileri boyunca yürür, geçitlerden geçer.
6. **Görev:** duraklar yol kenarında (gerçek iki durak + `Hash` ile seçilen yerler); durak adları sokak adlarından.
7. **Eski hayali şehir:** `GameSettings.Map` ile seçilebilir kalır; varsayılan Huzurevleri.

## Durum (2026-11-28, sürüm 0.4.0)

Yapılanlar:
- **Kurulum:** `Huzurevleri` sahnesi; varsayılan harita. Ayarlar → Harita ile hayali şehre dönülebiliyor.
- **Yollar:** asfalt, kavşak dolgusu, kaldırım ve bordür, şerit ve kenar çizgileri, 75 yaya geçidi.
- **Binalar:**
  - 172 bina gerçek tabanlarıyla.
  - Kat sayısı haritada varsa ondan, yoksa taban alanından: ≥450 m² için 10–14, ≥200 m² için 7–12, küçükler 3–6.
  - Okul turuncu cepheli, "OKUL" tabelalı; süpermarket binaları tek katlı, camlı, "MARKET" tabelalı.
  - Adı olan site (Şenbayrak Sitesi) giriş üstünde yazıyla.
  - Gerçek dükkân noktaları en yakın cephede tür adıyla: ECZANE (kırmızı "E" levhası), DÖNER, DONDURMA, MARKET, BAKKAL, PASTANE, GİYİM…
- **Çevre:** parklar, ~680 ağaç (bulvar ortasında palmiye ve çınar), 376 sokak lambası.
- **Trafik:** 38 araç yol grafiğinde, tek yön kurallarına uyuyor. Harita kenarından çıkan başka girişten dönüyor. OSM ışıkları 2 grupta 8 kafa, iki fazlı; kırmızıda geçme cezası.
- **Yayalar:** 72 kişi kaldırımda yürüyor, köşede karşıya geçiyor, araçlar onlara yol veriyor.
- **Duraklar:** 53 durak (OSM'deki 2 gerçek durak dahil), adı sokak adı: "80. Yıl Caddesi durağında inecek var!".
- **Dolmuş ve sesler:** tabela "İTİMAT 4 · Çarşı · Huzurevi · Kurttepe"; binen yolcular Adana'ya göre konuşuyor (Çarşı, Kurttepe, Tellidere, Esentepe).

Sonradan eklenenler (aynı gün):
- **Park şeritleri:** iki yönlü ara sokaklarda her bordür boyunca 2,2 m park şeridi; trafik şeritleri ortada kalıyor.
  - Gerekçe: sokak ekseninden binaya mesafe medyanda 14 m, %10'da 9 m.
  - Park etmiş araçlar (otomobil, panelvan, kamyonet; 1 km haritada ~1290), her birinin kutu çarpıştırıcısı var.
    - Önce birleşik mesh'lerdi; 1 km haritada 10 milyon köşe ve ~0,5 GB tuttu.
    - 0.5.0'dan beri her parça modelin mesh'ini paylaşan ayrı bir renderer. GPU Resident Drawer bunları örnekliyor, renk başına ortak malzeme var. Detail katmanında, uzakta çizilmiyorlar.
    - Ölçüm (AutoShot `osm memory`): ekran kartı belleği 1035 MB'tan 572 MB'a, mesh belleği 1772 MB'tan 834 MB'a indi.
  - Durakların ve başlangıç noktasının bordürü boş bırakılıyor.
- **Kaldırım köşeleri:** kavşak köşelerinde kaldırım taşı ve bordür birleşiyor (227 köşe).
- **Yayalar:** yürüme mesafesi bordürden en çok 1,4 m; binanın kaldırıma yaklaştığı yerde bordüre yakın yürüyorlar. Testte bina içinde 0 kişi.
- **Güzergâh:** yolcuların 5'te 4'ü İTİMAT 4 hattındaki ana yol duraklarında bekliyor. Ekranda hedef durağın sokak adı: "80. Yıl Caddesi · yolcu al".

Sonradan eklenenler (0.5.0):
- **Daha büyük harita:** çekirdek ~600 m'den ~1 km'ye çıktı (`Half = 500`).
  - İndirme kutusu `37.033443,35.273064,37.042849,35.284768`; ham veri `data/osm/huzurevleri_1km.osm.json`.
  - Dönüştürme: `tools/osm-convert.ps1 -In data/osm/huzurevleri_1km.osm.json -Half 500`.
  - Eski 600 m'lik ham veri `data/osm/huzurevleri.osm.json` olarak duruyor.
  - Trafik ve yaya sayısı haritanın kenar uzunluğuyla artıyor (alanıyla değil): 300 m'de 38 araç / 70 yaya, en çok 2 katı. 1 km'de 63 araç, 119 yaya; 408 bina, ~2000 ağaç, ~1290 park etmiş araç, 128 durak (29'u İTİMAT 4 hattında).
  - Dolmuş "80. Yıl Caddesi"nin harita merkezine en yakın (≥ 40 m) parçasında başlar; en uzun parça 1 km'lik haritada boş tarlaların kenarındaydı.
  - Kuzey kenarı gerçekte de seyrek (boş arsalar).
  - Bina tabanı kaldırımın tamamını örttüğü yerde yayalar geri döner (`OsmCity.WalkBlocked`); köşeyi binanın içinden kesen dönüş yapılmaz. Testte 119 yayadan 1'i hâlâ bir tabanın içinde görünebiliyor.
  - İndirmede adlar Latin-1 okunup bozulmuştu ("YÄ±l"); kök `CLAUDE.md`'deki nota bak.
- **Işık bake (`Editor/OsmBake.cs`):**
  - Şehir geçici olarak kurulur ve APV ona göre bake edilir (prob aralığı 3 m); sonra geometri sahneden silinir.
  - Oyun aynı geometriyi koddan kurar, bake'li probların ışığını alır. Mesh asset'i kaydedilmez; veri `Assets/Generated/Osm` altında.
  - Harita dosyası ya da `OsmCity` çıktısı değişince tekrar çalıştır: `Unity.exe -batchmode -quit -force-d3d12 -projectPath unity/SariDolmus -executeMethod SariDolmus.EditorTools.OsmBake.Bake` (editör kapalıyken).
- **Sola dönüş:** sola dönecek araç kavşak ağzında durup bekliyor. Bekleme koşulu: karşı yönden 28 m içinde kavşağa gelen ya da kavşağı karşıdan geçen bir araç, ya da karşıdan gelen dolmuş (30 m). Bekleyen başka sola dönenler engel sayılmıyor, kilitlenme olmuyor. Hayali şehirde de var.
- **Dükkânlar:** cephenin önünde 16 m'ye kadar olan dükkân noktaları o cepheye yazılıyor. Nokta binanın içindeyse (OSM'de sık), sokağa bakan cepheye 20 m içeriden de alınıyor.

Eksikler:
- Kaldırım şeritleri bina tabanlarının altından geçebiliyor; duvar örtüyor, yayalar etkilenmiyor.

## Tam mahalle (hazırlık, 2026-12-06)
Amaç: haritayı 1 km²'lik çekirdekten mahallenin tamamına büyütmek. Yalnız veri hazırlandı; oyun (`Assets/`) değişmedi, Unity'de denenmedi.

**Dönüştürücü:** `tools/osm_convert.py` (Python 3, yalnız standart kütüphane), `.ps1`'in birebir karşılığı.
- Aynı girdiyle aynı baytları yazar: `--in data/osm/huzurevleri_1km.osm.json --half 500` çıktısı bugünkü `Huzurevleri.json` ile bayt bayt aynı (sha256 6a5e13ab…). 600 m'lik ham veri de belgedeki 172 binayı veriyor.
- Bunun için PowerShell 5.1'in davranışını taklit eder: enlem/boylam `decimal` okunur, koordinat iki basamağa yuvarlanıp "550.60" biçiminde yazılır; alan köşeleri `double` olur ("244.4", "540"); etiket karşılaştırmaları büyük/küçük harf duyarsız.
- Yeni seçenek `--boundary <geojson> --buffer <m>`: kare yerine sınır poligonuna göre keser. Kare moddaki paylar (yollar +60 m, alan merkezleri +40 m, bina ve noktalar 0) poligon + buffer'dan ölçülür. Çıktıya `boundary` (x,z düz liste) ve `buffer` eklenir. `JsonUtility` tanımadığı alanları atladığı için mevcut yükleyiciyi bozmaması gerekir (Unity'de denenmedi).

**Kaynak:** Overpass, maps.mail.ru aynası (overpass-api.de o an 502 verdi), veri tarihi 2026-12-06T20:15Z. İki istek:
- sınır: `rel(13103840); out geom;` → `data/osm/huzurevleri_sinir.osm.json` (ham), `data/osm/huzurevleri_sinir.geojson` (138 köşeli halka)
- içerik: `data/osm/huzurevleri_tam.overpassql` → `data/osm/huzurevleri_tam.osm.json` (7,2 MB; 48.356 düğüm, 8.335 yol, 20 ilişki; bayt olarak kaydedildi, adlar doğru UTF-8)
- İndirme kutusu: sınırın kutusu + 150 m.

**Dönüştürme:**
`python3 tools/osm_convert.py --in data/osm/huzurevleri_tam.osm.json --boundary data/osm/huzurevleri_sinir.geojson --buffer 50 --lat0 37.0411119 --lon0 35.2812096 --name HuzurevleriTam --out data/osm/HuzurevleriTam.json`
- Buffer 50 m. Sınır çoğu yerde bulvarların ortasından geçiyor; 50 m, karşı kaldırımdaki ilk bina sırasını da alıyor. Yollar sınırın 110 m dışına kadar uzuyor.
- Orijin sınır kutusunun ortası (37.0411119 K, 35.2812096 D). Sınır x −911…+911, z −1539…+1539 m; `half` = 1590 (poligon + buffer'ı içine alan kare).
- Eski çekirdeğin orijini yeni koordinatlarda (−203,8; −327,9). Eski 1 km'lik kare x −704…+296, z −828…+172 aralığında.
- İzdüşüm yine eşdikdörtgen. 3 km'de kuzey ve güney uçlarında hata 0,2 m'nin altında.
- Genel görünüm: `data/osm/HuzurevleriTam_genel.png`.

**Sayılar (dönüştürülmüş JSON; tam mahallede sınır + 50 m, yollar + 110 m):**

| | eski 1 km | tam mahalle |
|---|---|---|
| alan | 1,0 km² kare | poligon 2,94 km² (buffer'lı ~3,35) |
| araç yolu (way) | 198 | 701 |
| araç yolu uzunluğu | 25,6 km | 96,2 km |
| kavşak düğümü (≥3 kol) | 190 | 716 |
| bina | 408 (kat bilgili 1) | 1.214 (kat bilgili 6) |
| yaya yolu (footway/steps/path, ham) | — | 998 parça, 63,6 km (oyunda kullanılmıyor) |
| trafik ışığı düğümü | 14 | 70 |
| yaya geçidi düğümü | 127 | 675 |
| otobüs durağı | 10 | 56 (45'i adlı) |
| dükkân/amenity noktası | 27 | 94 (27 eczane, 19 süpermarket, 14 bakkal…) |
| alan (park/çim/otopark…) | 79 | 247 (57 park, 138 çim, 30 otopark) |
| ağaç | 33 | 328 |
| sokak lambası | 0 | 0 (OSM'de yok) |

Yol türleri (tam): residential 396, secondary 117, primary 104, unclassified 22, secondary_link 21, primary_link 17, motorway_link 12, tertiary 5, trunk 4, motorway 2, living_street 1.

**Gerçek hatlar (OSM route ilişkileri, poligon içindeki uzunluk):**
- Otobüs:
  - 7/C (Özel Halk Otobüsü): 5,1 km; İsmet Atlı Cd. ve 771xx sokakları
  - 151: 4,4 km
  - 172: 4,1 km
  - 153 (Şambayadı–Balcalı): 3,4 km; 80. Yıl Cd., İsmet Atlı Cd., Türkmenbaşı Blv.
  - 144F: 3,3 km
  - 142: 1,7 km
  - 154F/B, 144B, 114F: ~0,8 km, Turgut Özal ve Süleyman Demirel bulvarlarında
  - 157: 0,4 km
- Dolmuş (`share_taxi`): OSM'de yalnız "5 Numara: Regülatör Köprü => M1 AVM" var, mahalleye 190 m giriyor (Mavi Bulvar).
- İTİMAT 4 OSM'de yok; o hat bilgisi yukarıdaki Moovit kaynaklarından.

**Bilinen sorunlar (üreticiye iş yükü sırasıyla):**
1. **Katlı kesişmeler:** güneyde Adana–Silifke Otoyolu (O-51, motorway, poligon içinde ~2,9 km) ve iki büyük kavşağı (Türkmenbaşı, Alparslan Türkeş) var.
   - Köprüler: Alparslan Türkeş Bulvarı trunk köprüsü (~0,5 km × 2), Türkmenbaşı Blv. köprüleri.
   - Alt geçitler: Türkmenbaşı Blv. ve iki secondary alt geçit (`tunnel=yes`, `layer=-1`).
   - Yaya köprüleri ve alt geçitleri de var.
   - Dönüştürücü ve `RoadNet` her şeyi zemin düzleminde çiziyor. Paylaşılan düğüm yoksa kesişen yollar birbirinin içinden geçiyor.
   - En basit çözüm: otoyolu ve rampalarını dışarıda bırakmak (otoyolun güneyi ayrı bir parça gibi). Aksi halde köprü yüksekliği ve rampa gerekir.
2. **Kare varsayımı:**
   - `half` her yerde kare kabul ediliyor:
     - `RoadNet` harita kenarı düğümünü `|x|,|z| > half+20` ile buluyor
     - `ConnectDeadEnds` ve `OsmCity` dönüş cepleri `half-5` kullanıyor
     - çevre duvarları `half+45`'te
     - zemin ve yansıma probu `half` ile ölçekleniyor
     - araç/yaya sayısı `half/300`'e bağlı, en çok 2 katı
     - harita kamerası da `half`'e göre
   - Harita 1,8 × 3,1 km; `half` = 1590 olunca doğu–batı kenarındaki yollar kenar sayılmaz. Trafik oradan geri dönemez; duvarlar ±1635 m'de olduğu için doğu ve batıda ~700 m'lik boş şerit oynanabilir alanda kalır.
   - `boundary` alanı bunun için konuldu; yükleyicinin onu okuması gerekir.
3. **Ölçek ve performans:**
   - Mevcut haritanın 3–4 katı: bina 3×, yol 3,8×, park etmiş araç kabaca 4.400–4.900 (1 km'de ~1.290; yol uzunluğuyla orantılı tahmin).
   - Tek parça bake ve tek sahne yerine bölge bölge yükleme ya da uzak mesafede sadeleştirme gerekebilir.
   - Işık bake süresi (1 km'de ~22 dk) de alanla büyür.
4. **Çift yönlü bulvarlar:**
   - Ana caddelerin çoğu iki ayrı tek yönlü yol: 80. Yıl, İsmet Atlı, Kasım Ener, Turgut Özal, Türkmenbaşı, Alparslan Türkeş, Süleyman Demirel, Suna Kan, Mavi Bulvar…
   - Mevcut kod bunu 1 km'de taşıyor ama orta refüj ve sola dönüş geçişleri büyük ölçekte daha sık.
5. **Göbekli kavşaklar:** 26 `junction=roundabout` parçası var (Turgut Özal, Alparslan Türkeş, Türkmenbaşı, 80. Yıl üzerinde). Dönüştürücü bunları tek yön yapıyor; göbek içi geçiş ve yol verme kuralı yok.
6. **Metro:**
   - Adana metrosu mahalleden geçiyor: 3 istasyon, 3 metro girişi.
   - Bir bölümü tünelde (`layer=-1`), bir bölümü viyadükte (`layer=1/2`). ~1,3 km'lik kısmı etiketsiz, yani zeminde görünüyor.
   - Dönüştürücü raylarla ilgilenmiyor. Haritada `train_station` binaları var (eski 1 km'de 1, tamda 3).
   - Önerilen Turgut Özal–Şehir Hastanesi tramvay hattı `railway=proposed`.
7. **Su:**
   - Güneyde "Sulama Kanalı" (açık kanal, `waterway=river`), parklarda havuzlar var; dönüştürücü suyu hiç almıyor.
   - Kanalı geçen yollarda köprü etiketi yok; kanal bazı yerlerde `culvert`.
8. **Büyük alanlar:**
   - 6,2 ha inşaat alanı (`landuse=construction`)
   - 2 mezarlık (2,0 ha ve 0,5 ha)
   - 1,3 ha tarla
   - Gündoğdu Koleji (1,0 ha), 2 lise
   - semt pazarı (`amenity=marketplace`, 0,66 ha; dönüştürücü almıyor)
   - Karayolları ağaçlandırma alanı (`landuse=forest`, 0,75 ha; dönüştürücü almıyor)
   - Hastane yok.
9. **Eksik veri:**
   - Binaların %99,5'inde kat bilgisi yok (1.214'ten 6'sında var); kat sayısı yine `Hash` ile seçilecek.
   - Otoyolun güneyinde sokak ağı var ama bina tabanları çok seyrek (OSM'de çizilmemiş). Orası boş görünür.
   - Araç yolu uzunluğunun %21'i adsız (20,2 km; eski 1 km'de %15); durak adları bu yüzden bazen boş kalır.
   - Sokak lambası OSM'de hiç yok.
10. **Dönüştürücünün atladıkları:**
    - 31 `service` yolu (site içi, otopark koridoru)
    - ilişki (multipolygon) olarak çizilmiş 1 cami, 1 park, 1 sosyal tesis
    - `natural=water`, `landuse=forest`, `amenity=marketplace` alanları
    - 4 `bench` ve 1 `fountain`, `shops` listesine dükkân gibi giriyor (eskisinde de öyle)

## Tam mahalle oyunda (2026-12-07, 0.7.3'e)
Oyundaki "Huzurevleri" haritası artık mahallenin tamamı (`Assets/Resources/Map/HuzurevleriTam.json`). Eski 1 km'lik dosya (`Huzurevleri.json`) yalnız test için duruyor (`-sdOsmMap Huzurevleri`); başka orijinde olduğu için ışığı yeni bake'e uymaz.

**Üretme:**
`python3 tools/osm_convert.py --in data/osm/huzurevleri_tam.osm.json --boundary data/osm/huzurevleri_sinir.geojson --buffer 50 --lat0 37.0411119 --lon0 35.2812096 --name HuzurevleriTam --drop-kinds motorway,motorway_link --cut-grade --start=-204,-328 --out unity/SariDolmus/Assets/Resources/Map/HuzurevleriTam.json`
- Yeni seçenekler varsayılan kipi değiştirmez (1 km'lik dönüşüm yine sha256 6a5e13ab…, `data/osm/HuzurevleriTam.json` yine b1e3387c…).
- `--drop-kinds motorway,motorway_link`: Adana–Silifke Otoyolu ve rampaları haritada yok (yeşil koridor boş kalır). Otoyolun iki yanı batıda Türkmenbaşı, doğuda Alparslan Türkeş bulvarıyla bağlı.
- `--cut-grade`: ortak düğümü olmadan kesişen iki yoldan sınıfı yüksek olanın köprü/tünel parçası çıkarılır, geride kalan çıkmaz kollar önceki kavşağa kadar budanır (kapalı uç bırakmaz). Üç yer: Türkmenbaşı Bulvarı'nın Hilmi Kürklü Caddesi altındaki tüneli (yan yollar düz kavşakla geçer), Alparslan Türkeş Bulvarı'nın Kasım Ener göbeği üstündeki ve Mavi Bulvar üstündeki trunk köprüleri (yanlardaki primary kollar düz geçer). Otoyolun üstündeki köprüler (Türkmenbaşı, Alparslan Türkeş primary) çakışma kalmadığı için zeminde düz yol.
- `--start x,z`: dolmuş `80. Yıl Caddesi`'nin bu noktaya en yakın parçasında başlar (eski 1 km haritanın merkezi; ilk görüntü eskisiyle aynı yer).
- Sonuç: 2.774 düğüm, 678 yol, 1.214 bina (11'i şeride taştığı için konmaz), 247 alan, 56 durak. Oyunda 887 kavşak düğümü, 1.267 kenar, 140 harita kenarı düğümü.

**Göbekli kavşaklar:** 43 `junction=roundabout` parçası tek yönlü kenar olarak geliyor; kavşak dolgusu ve kaldırım kesimi bunları düzgün halka çiziyor, ortadaki ada OSM'deki çim alanla ya da toprakla dolu (tarama: Ali Bozdoğanoğlu / Mavi Bulvar, Kasım Ener, Turgut Özal göbekleri). Göbekte yol verme kuralı yok (eskisi gibi).

**Oyun tarafı** (`unity/CLAUDE.md` → "Tam mahalle"): çokgen sınırı, kenar duvarları, trafik/yaya balonu, `LazyCells`, İTİMAT 4 hattı, yeni online kanalı.

**Işık bake (APV):** `OsmBake` artık tam haritayı bake eder, prob aralığı 4,5 m (1 km haritada 3 m idi; `SD_APV_SPACING` ile değişir). 2026-12-07, Linux, `-force-vulkan`, CPU lightmapper: 51,4 dk (Bake() 50,8 dk; 8,6 dk "packing", gerisi LightBaker 12 çekirdek), 4.285.910 prob, 30.202 statik renderer. `Assets/Generated/Osm` 318 → 478 MB (git dışı); oyuna giren hücre verisi CellData 100 → 151 MB (+ aynı boyda CellOptionalData). Linux derlemesi 370 → 422 MB.

**Ölçüm (2026-12-07, Radeon 890M, 2880×1800, Yüksek, power-saver; 0.7.2 derlemesi ile yeni derleme sırayla, iki çift; `-sdPerf -sdPerfQuick -sdPerfViews street,cab`; makine bake'ten sonra ısınmıştı, iki derleme de sabah ölçümünden ~1,6 kat yavaş, karşılaştırma çift içinde):**

| | eski 1 km (0.7.2) | tam mahalle |
|---|---|---|
| GPU street (medyan ms) | 21,09 / 20,64 | 19,84 / 19,95 |
| GPU cab | 27,39 / 27,24 | 25,78 / 25,77 |
| ana iş parçacığı işi street (dünya akarken / donuk) | 22,8–23,1 / 13,7–13,9 | 24,1–24,7 / 15,2–15,6 |
| ana iş parçacığı işi cab | 26,3–28,2 / 16,2–16,6 | 29,9–31,1 / 17,3–17,8 |
| `[SariDolmus] map` satırı / ilk AutoShot satırı (süreçten) | 4,5 / 9,5 s | 5,0 / 10,5–11,0 s |
| harita kurulumu (Awake içi) | — | 2,0 s (Awake toplam 3,4 s) |
| RSS (ölçüm boyunca medyan) | 973–982 MB | 1.362–1.366 MB |
| amdgpu GTT (medyan) | 2.509–2.535 MB | 1.902–2.317 MB |
| birleşik mesh tamponları | 315 MB | 223 MB (`LazyCells` kapalıyken 887 MB) |

- Sabah (makine serin, aynı ölçüm, ardışık tek koşu): eski street GPU 12,74 / cab 16,01 ms, yeni 13,34 / 18,09; ana iş street 8,79 → 10,05 ms.
- Ekran kartı tarafı eskisi kadar (yeni bake'te biraz hızlı). Ana iş parçacığı ~1–2 ms ağır: sahnede 3 kat ağaç (7.363), şehir hücresi ve kavşak/sinyal var; Unity'nin görünürlük ayıklaması bunları dolaşıyor (`parked cars off` A/B'si, LazyCells'ten önce: −0,7…−0,8 ms). Ağaçları da hücre hücre kurmak sonraki adım olabilir.

## Aşamalar
1. veri + dönüştürücü
2. yollar ve binalar (bake'siz)
3. trafik
4. durak, yolcu, yaya
5. dolmuş hattı adları, sesler
6. bake ve performans
7. kurulum dosyası
