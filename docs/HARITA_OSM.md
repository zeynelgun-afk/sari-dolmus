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

## Aşamalar
1. veri + dönüştürücü
2. yollar ve binalar (bake'siz)
3. trafik
4. durak, yolcu, yaya
5. dolmuş hattı adları, sesler
6. bake ve performans
7. kurulum dosyası
