# Mağaza (Sanayi) – araştırma notu ve tasarım

Tarih: 2026-11-27. Oyun içi mağaza (B tuşu, "Sanayi") için yapılan kısa web araştırması ve bundan çıkan tasarım kararları. Kod: `Assets/Scripts/Shop/Shop.cs` (katalog, kayıt, uygulama) ve `Assets/Scripts/UI/ShopScreen.cs` (IMGUI ekran).

## Bulgular

1. **Az sayıda kademe, her kademe hissedilsin.** Hill Climb Racing'de motor, süspansiyon ve lastik ayrı ayrı yükseltiliyor. Dördüncü yükseltme araca göre değişiyor. Fiyatlar ilk kademelerde ucuz, sonra katlanarak artıyor ([GameRevolution](https://www.gamerevolution.com/guides/58062-hill-climb-racing-upgrades), [HCR2 wiki](https://hillclimbracing2.fandom.com/wiki/Vehicle_Upgrades/fa)). Forza'nın Street/Sport/Race lastik basamaklarında oyuncular, alt basamakların "işe yaramaz" hissettirdiğinden şikâyet ediyor ([Forza forumu](https://forums.forza.net/t/what-is-one-thing-you-wish-was-different-with-performance-upgrades/713811)). Bu yüzden her kademenin farkı sürüşte gerçekten hissedilmeli.
2. **Fiyat üstel, fayda doğrusal artar.** Artımlı (idle) oyunların standart formülü: `fiyat = taban × büyüme^seviye`, üretim ise doğrusal ya da polinom artar. Bu yapı, oyunun ilerleyen kısmında bir sonraki yükseltmeye kadar geçen süreyi uzatır ([Game Developer – Math of Idle Games](https://gamedeveloper.com/design/the-math-of-idle-games-part-i), [Tuts+ – Numbers getting bigger](https://code.tutsplus.com/numbers-getting-bigger-the-design-and-math-of-incremental-games--cms-24023a)). Kısa bir oyunda büyüme oranını ~2–2,5 tutmak yeterli; daha yüksek oran oyuncuyu "grind"e iter.
3. **Musluk (faucet) ve gider (sink) dengesi.** Para kazanılan yerler (ücret, bahşiş) ile harcanan yerler (mağaza, ceza) dengede olmalı. Gider yoksa para birikir ve değerini yitirir. Rehberlerde her ilerleme basamağında musluk/gider oranı için ~1,1–1,3 öneriliyor ([Medium – Sinks & Faucets](https://medium.com/1kxnetwork/sinks-faucets-lessons-on-designing-effective-virtual-game-economies-c8daf6b88d05), [StraySpark – Why economies break games](https://www.strayspark.studio/blog/game-economy-balancing-spreadsheets), [Unity – Game economy design guide](https://unity.com/en/resources/game-economy-design-guide)). Gelir artarken fiyatlar sabit kalırsa orta oyunda satın almalar anlamsızlaşıyor.
4. **Kazancı artıran yükseltmeler dikkatli fiyatlanmalı.** Bus Bound'da yolcu beğenisi yeni çarpanları, durakları ve kozmetik araçları açıyor. Eleştirmenler bunu otobüsle şehirde dolaşmak için güçlü bir neden olarak görüyor ([Bus Bound incelemesi](https://lootlevelchill.com/reviews/bus-bound-review/), [Xbox Wire](https://news.xbox.com/en-us/2026/05/01/bus-bound-transit-hero/)). Public Transport Simulator'da her aracın kendi yükseltmeleri ve boyaları var, kaza yapınca deneyim puanı gidiyor ([App Store](https://apps.apple.com/us/app/id936407606)).
5. **Kozmetik = kendini ifade.** Performans yükseltmelerinin bir tavanı var ve kolayca "parayla kazanma" (pay-to-win) şikâyetine dönüşebiliyor. Kozmetiklerin tavanı yok, kimlik ve sahiplik hissi veriyor ([Yu-kai Chou – Octalysis](https://yukaichou.com/gamification-analysis/heroes-of-the-storm-octalysis-live-analysis/)). Kozmetiğin elde kalmayı (retention) ne kadar etkilediği tartışmalı; oynanış ve ilerleme daha belirleyici ([games.gg](https://games.gg/news/is-in-game-customization-really-what-keeps-players-hooked/)). Özensiz renk değişimini oyuncu fark ediyor ([Practical Game Design](https://www.oreilly.com/library/view/practical-game-design/9781787121799/a822a6d2-3ec6-4bd4-be39-daf935e5d53a.xhtml)).
6. **Seçim anlamlı olmalı, tek doğru olmamalı** ([Game Developer – How to power up players with upgrades](https://gamedeveloper.com/design/how-to-power-up-players-with-upgrades)). Forza'nın Upgrade Shop'u performans ve görsel parçaları ayrı sekmelerde gösteriyor; performans tek bir göstergeyle (PI) özetleniyor ([Windows Central – FH5 upgrade guide](https://www.windowscentral.com/forza-horizon-5-upgrading-guide)).
7. **Fiyatlar kazançla orantılı olmalı.** NFS ProStreet ve Unbound'da parça fiyatlarının yarış ödüllerinin çok üstünde olması oyuncuları sıkmış ([EA forum](https://forums.ea.com/discussions/need-for-speed-franchise-discussion-en/increase-in-money-earned-in-races/9287697/replies/9287698), [Screen Rant](https://screenrant.com/need-for-speed-unbound-upgrade-car-performance/)).

## Sarı Dolmuş'a uyarlama

**Ekonomi.** Bir sefer ortalama 2–3 yolcu ve 100–150 m mesafe → `yolcu × (20 + 0,15 × mesafe)` ≈ 80–120 TL. Bir sefer 1–2 dakika sürüyor, yani dakikada ~60–100 TL kazanılıyor. Hedefler:
- Bir kalemin ilk kademesi 2–4 seferde alınabilsin: 250–500 TL.
- Bir kalemin son kademesi ~20–30 dakika sürsün: 1400–2800 TL.
- Tüm performans kalemleri ~2–3 saatlik oyunda bitsin; kozmetikler bunun yanında yavaş yavaş toplansın.
- Büyüme oranı kademe başına ×2,3–2,4.

Giderler: mağaza ve kırmızı ışık cezası (−50 TL). Kasa artık kalıcı (`garaj.json`). Oyun bitse de kasa korunur, çünkü mağazanın anlamı birikimden geliyor.

**Performans** (3 kademe, `BusController` alanları):

| Kalem | Etki (K1 / K2 / K3) | Fiyat | Neden |
|---|---|---|---|
| Motor yazılımı | tork ×1,08 / 1,16 / 1,25 (`TorqueMul`) | 400 / 950 / 2200 | 319 CDI'ya ECU ayarıyla gerçekte ~%15–25 tork eklenebiliyor. 1. viteste çekiş lastikle sınırlı, fark 2. vitesten sonra hissediliyor. |
| Lastikler | μ +0,04 / 0,08 / 0,12, ıslak kaybı %25 → 21 / 18 / 15 (`GripAdd`, `WetLoss`) | 300 / 700 / 1600 | Viraj ve frende tutuşu artırır, yağmur modunu (K) anlamlı kılar. Kalkışta 1. vitesin çekiş sınırını yükseltir. |
| Frenler | fren kuvveti ×1,1 / 1,2 / 1,3 (`BrakeMul`) | 250 / 600 / 1400 | Fabrika freni (~0,76 g) lastik sınırının (~0,85 g) altında. ABS yine tutuşla sınırlı; en iyi sonuç lastikle birlikte alınır (kalemler birbirini tamamlar). |
| Süspansiyon | viraj denge çubuğu ×1,25 / 1,5 / 1,8, amortisör ×1,1 / 1,2 / 1,3 | 250 / 600 / 1400 | Yatmayı azaltır. Yaylara dokunulmadı, sürüş yüksekliği ve dinlenme telemetrisi değişmiyor. |
| Yolcu konforu | ücretin %10 / 20 / 30'u kadar bahşiş (`Mission.TipRate`) | 500 / 1200 / 2800 | Gelir artıran tek kalem, en pahalısı bu yüzden. K1 kendini ~60 dakikada amorti eder, ekonomiyi kırmaz. |

**Kasıtlı olarak eklenmeyenler**
- **Koltuk kapasitesi:** Dolmuş ruhsatı koltuk sayısına bağlı, modelde de 14 koltuk var. Fazla yolcu görünmez olurdu.
- **Yakıt verimi:** Oyunda yakıt sistemi yok.
- İkisi de ileride eklenebilir (yakıt sistemi gelirse "eko yazılım" kademesi).

**Görünüm ve ses** (her seçenek bir kez alınır, sonra ücretsiz değiştirilir; varsayılanlar bedava):
- **Boya:** klasik sarı, limon sarısı, hardal, turuncu, krem, turkuaz (500–1200 TL). `Paint` malzemesinin kopyaları.
- **Torpido halısı:** bordo, zümrüt, lacivert, siyah, mor (200–250 TL). `DashVelvet` ve ponponlarla birlikte saçak da bu rengi alır.
- **Jantlar:** gümüş, krom, mat siyah, altın (400–900 TL). Renk, parlaklık ve metaliklik değişir.
- **Ön cam saçağı:** püsküllü kadife bant (350 TL). Koddan primitive'lerle kuruluyor, güzergâh tabelasının yazısını kapatmıyor.
- **Güzergâh tabelası stili:** klasik beyaz, sarı-siyah, LED turuncu (300–600 TL).
- **Arka cam yazısı:** "ANAMIN DUASI", "MAŞALLAH", "KADER YOLCUSU" (250–300 TL).
- **Korna:** klasik, havalı korna, melodili, tiz bip (200–700 TL). Hepsi sentezle üretiliyor; melodi özgün bir arpej, bilinen bir ezgi değil.

**Arayüz ve akış**
- B tuşu mağazayı açar (B başka bir işe bağlı değildi). Kapatmak için B ya da Esc.
- Oyun `Time.timeScale = 0` ile donar (harita ve duraklatmayla aynı kalıp). Kamera dolmuşun ön sağ çeyreğinden yavaşça döner; panel solda olduğu için kadraj sağa kaydırılır (`CameraRig.FrameShiftDeg`).
- **Mağazada hiç yazı yok** (kullanıcı isteği, 2026-11-27): her şey 3D nesne, fareyle tıklanır.
  - Üstte sekmeler: İngiliz anahtarı = performans, boya fırçası = görünüm; kırmızı çarpı = kapat.
  - Performans: motor bloğu, lastik, delikli fren diski, yay ve amortisör, koltuk. Yanlarında üç kademe lambası ve sonraki fiyat kadar altın para yığını (250 TL başına bir para; para yetmiyorsa gri). Tıkla = sonraki kademeyi al.
  - Görünüm: boya kutuları, kadife halılar, jantlar, saçak, tabelalar, arka camlar (her kelime bir beyaz çizgi), kornalar (1–3 boru ya da küçük düğme). "Yok" seçeneği kırmızı yasak işareti. Takılı olanın altında sarı ışıklı taban, alınmamışların altında para yığını. İlk tıklama dolmuşta dener (paralar zıplar), ikinci tıklama satın alır; mağaza kapanınca denenen geri alınır.
  - Kasa: altta altın külçe (5000 TL) ve para (500 TL) sırası.
  - Fare üstüne gelen nesne büyür; alınca nabız gibi atar, para yetmezse titrer.
- **Hile kodu:** başlangıç ve duraklatma (Esc) menüsünde "Hile kodu" kutusu; `123` (ya da `hileolsun123`) kasaya 10.000 TL ekler.
- Kayıt dosyası: `Application.persistentDataPath/garaj.json` (kasa, kademeler, sahip olunan ve takılı seçenekler). Önce geçici dosyaya yazılıp sonra yer değiştiriliyor. AutoShot (`-sdShots`) çalışırken kayıt okunmaz ve yazılmaz (`Shop.Persist`), çünkü test kopyası aynı veri klasörünü paylaşıyor.

## Sonraki adımlar
- Oyuncu geri bildirimine göre fiyat ve etki tablolarını ayarla (hepsi `Shop.cs` başındaki dizilerde).
- Kademeler arasında başarı kilidi (ör. "50 yolcu taşı → Kademe 3 açılır") düşünülebilir; şimdilik sadece para var.
- Kaza ve yaya cezasını kasaya bağlamak (gider) ekonomi derinliği katar.
