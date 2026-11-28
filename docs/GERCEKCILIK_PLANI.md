# Gerçekçilik planı: Sarı Dolmuş (Unity 6.6 URP)

## Uygulama durumu (2026-11-27)
Kararlar:
- **Fizik:** gerçekçi; Y tuşu arcade yardımını açar.
- **Asset:** dışarıdan indirme yok; doku, ses ve modeller kodla üretiliyor.
- **Hedef:** 1080p ve 60 FPS.
- **Şehir:** tek, sabit sahne.

Doğrulama AutoShot (`tools/unity-test.ps1 shots`) ile yapıldı.

| Faz | Durum | Yapılan | Eksik / not |
|---|---|---|---|
| 0 Render | ✅ | GRD + occlusion, STP 0,77, gölge 120 m/4096, Neutral + bulutlu hava rengi, bloom, vinyet, film grain, motion blur (`RenderSetup.cs`, `Game.SetupPostFx`) | — |
| 1 Işık | ✅ (bake sonucu ayrıca kontrol ediliyor) | Şehir sahneye kaydediliyor (`CityBake.cs`), global APV + sky occlusion, 40 box-projected cadde probu (açılışta çiziliyor) | Gece için bake edilmiş senaryo yok |
| 2 Fizik | ✅ | (2026-11-27: araç Karsan J10 sınıfına geçti, 96 hp / 240 Nm, 5 ileri, 2,7 t, 0–60 ≈ 10 s; aşağıdaki Sprinter değerleri eski) Rigidbody + raycast süspansiyon, brush lastik, 319 CDI tork eğrisi, 9 ileri otomatik vites, Ackermann, ABS, ESC, yolcuya göre kütle, ıslakta %25 daha az tutuş | Debriyaj kayması yok; manuel vites yok |
| 3 Ses | ✅ | Yüklü/yüksüz motor döngüleri, turbo, lastik, rüzgâr, kayma, kapı, bozuk para, içeride low-pass, trafikte Doppler'li 3D uğultu | Kaydedilmiş gerçek sesler yok (hepsi sentez) |
| 4 Malzeme/model | 🟡 | Normal map'ler (asfalt, kaldırım, sıva, taş); Blender'da çınar, servi, palmiye ve jenerik otomobil | Trim sheet cepheler, decal'lar, iskeletli insan modelleri yapılmadı |
| 5 Kamera | ✅ | Yaylı takip, ileri bakma, hıza göre FOV, çarpışma sarsıntısı, iç kamerada kafa eğilmesi, bina ve ağaç kaçınması | — |
| 6 Trafik/yaşam | ✅ | IDM, iki fazlı trafik ışıkları, kırmızıda geçme cezası, yaya geçidinden ışığa göre geçen yayalar, el kaldıran yolcular, "İnecek var!", biniş anında ücret, güzergâh tabelası, B-14a levhaları, sarı-siyah bordürler, simit arabası, büfe | Sol dönüşte karşıdan gelene yol verme ve MOBIL şerit değiştirme yok |
| 7 Hava/saat | ✅ | (2026-11-28) N: gündüz / gün batımı / gece / dolunaylı gece (koddan üretilen HDR gökyüzü: yıldızlar, ay, güneş parıltısı); K: bulutlu / yağmur / kar / rüzgâr / fırtına (kar örtüsü + az tutuş, rüzgârda sallanan ağaçlar, uçuşan yapraklar, şemsiyeli yayalar). Islak yol, sokak lambası ışıkları, yanan pencereler, farlar | Su birikintisi decal'ları ve hacimsel ışık huzmesi yok |
| 8 Performans | ✅ ölçüldü | Batch ölçümü: ortalama 8,6 ms (116 FPS), en kötü 13 ms | Gerçek pencerede, hedef donanımda ölçülmedi |
| Ek: J9/J10 gövde | ✅ | Kullanıcı isteği: Türkiye dolmuşlarının önü düz. `make_dolmus.py` Karsan J9 Premier / J10 tipi düz burun, dik ve büyük ön cam, ızgara + dikdörtgen farlar, uzun kollu aynalar, motor kapağı, kokpit 0,45 m önde; marka logosu yok. Kaynak: Wikipedia "Karsan J10" (5,7/6,27 m, 1,95 m, 2,47 m; 2,3 L 96 hp, 240 Nm, 5 ileri), "Peugeot J9", Karsan zaman çizelgesi | Dingil mesafesi eski modelden (4,4 m; J10 uzun 3,86 m). J9 Premier'in resmi ölçüleri bulunamadı |
| Ek: Mağaza | ✅ | B tuşu "Sanayi": 5 performans kalemi × 3 kademe (motor, lastik, fren, süspansiyon, konfor/bahşiş), 7 görünüm/ses grubu (boya, torpido halısı, jant, saçak, tabela, arka cam yazısı, korna), kalıcı kasa (`garaj.json`). Araştırma ve denge: `docs/MAGAZA_ARASTIRMA.md` | Fiyatlar oyuncu geri bildirimiyle ayarlanacak |

Hazırlanma: 2026-11-27. Kaynaklar: web araştırması (aşağıdaki linkler) ve `docs/ARASTIRMA.md` (GitHub repoları). **(tahmin)** işaretli değerler kaynaktan değil, başlangıç ayarı olarak bizim önerimiz.

## Şu anki durum
| Alan | Şimdi | Gerçekçiliği en çok sınırlayan şey |
|---|---|---|
| Işık | 1 directional ışık + trilight ambient, gradyan gökyüzü | Ara sokak ve balkon altları kararmıyor; her yer aynı aydınlıkta |
| Render | Forward+, SSAO açık, HDR; gölge mesafesi 50 m; APV, GPU Resident Drawer ve STP kapalı | 50 m'den uzakta gölge yok; tonemapping ve renk ayarı yapılmamış |
| Malzeme | Kodla üretilen tek katmanlı dokular, normal/roughness haritası yok | Yüzeyler plastik görünüyor; kir, çatlak, yama yok |
| Modeller | Dolmuş Blender'da (iç mekânlı); binalar kutu, ağaçlar küre, insanlar kutu figür | Ağaçlar ve insanlar oyuncak gibi |
| Araç fiziği | Kinematik arcade fizik, lastik modeli yok | Ağırlık aktarımı, süspansiyon ve vites hissi yok |
| Ses | Sentezlenmiş tek motor döngüsü + korna | Yük, vites, rüzgâr, yol ve şehir sesi yok; içeride ses değişmiyor |
| Trafik | Bezier şeritler, sabit takip | Trafik ışığı yok, kavşakta arabalar birbirinin içinden geçiyor |
| Yayalar | Blok çevresinde dikdörtgen tur | Karşıdan karşıya geçen, el kaldırıp dolmuş çağıran kimse yok |
| Hava | Sabit bulutlu gündüz | Yağmur, ıslak yol ve gece yok |

**Mimari ön koşul:** Şehir oyun başlarken `CityBuilder` ile koddan kuruluyor. APV ışık bake'i, yansıma probları ve NavMesh ise sahnede kalıcı duran geometri ister. Bu yüzden Faz 1'in ilk işi şehri **editörde bir kez üretip sahneye/prefab'a kaydetmek**: `Sarı Dolmuş → Şehri sahneye kur` menüsü. Oyunda yine kod kurabilir, ama bake edilmiş sahne varsayılan olur.

## Fazlar
Sıralama "gerçekçilik kazancı / emek" oranına göre. Emek: **S** = yarım gün, **M** = 1–2 gün, **L** = 3+ gün (Claude ile birlikte çalışma süresi, tahmin). Her fazın sonunda AutoShot testi çalıştırılır ve ekran görüntüsü önceki sürümle karşılaştırılır.

### Faz 0: Render temeli (S)
- GPU Resident Drawer + GPU occlusion culling.
  - Gereksinimler: Forward+ (zaten var), SRP Batcher, BatchRendererGroup Variants = Keep All, static batching kapalı, Depth Priming = Auto. [GRD](https://docs.unity3d.com/Manual/urp/gpu-resident-drawer.html)
- STP yukarı ölçekleme, render scale ≈ 0,77. Diğer efektlerin performans bütçesini bu açar. [URP 17](https://docs.unity.com/en-us/engine/current/manual/render-pipelines/universal-render-pipeline/urp-whats-new)
- Gölgeler: 4 cascade, mesafe ~120 m, 4096 çözünürlük, yumuşak gölge, düşük güneş şiddeti **(tahmin)**. [Gölge çözünürlüğü](https://docs.unity3d.com/Manual/urp/shadow-resolution-urp.html)
- Neutral tonemapping ile hafif soğuk ve az doygun bulutlu hava renk ayarı. Post Exposure gözle ayarlanır; URP'de otomatik pozlama yok. [Tonemapping](https://docs.unity.com/en-us/engine/6000.6/manual/post-processing-and-full-screen-effects/urp/effect-list/tonemapping.md)
- SSAO Blue Noise yöntemine alınır, After Opaque kapalı kalır. [SSAO](https://docs.unity3d.com/Manual/urp/ssao-renderer-feature-reference.html)
- Motion blur "Camera Only" moduna alınır; dolmuşun kendisi motion vector üretmez, böylece takip görüntüsü net kalır. [Motion blur](https://docs.unity3d.com/Manual/urp/Post-Processing-Motion-Blur.html)
- **Doğrulama:** AutoShot görüntüleri ve Profiler'da 1080p'de FPS.

### Faz 1: Işık ve yansıma (M)
- Şehri editörde sahneye kaydetme menüsü (yukarıdaki ön koşul). Binalar Static işaretlenir.
- Adaptive Probe Volume + Sky Occlusion, Unity 6.6'nın yeni Compute Light Baker'ı ile bake. Ara sokaklar ve balkon altları doğal olarak kararır; en büyük görsel sıçrama budur. [APV](https://docs.unity.com/en-us/engine/6000.0/manual/lighting-overview/lighting/probevolumes/concept), [6.6](https://docs.unity.com/en-us/engine/6000.6/manual/whats-new/unity66)
- Her cadde parçasına box-projected yansıma probu (6.3'ten beri döndürülebiliyor). Dolmuş camları ve boya bu sayede doğru yansır. [6.3](https://docs.unity.com/en-us/engine/6000.6/manual/whats-new/unity63)
- Gökyüzü: Poly Haven'dan CC0 bulutlu HDRI (indirmeden önce onay alınır).
- SSR ve Surface Cache GI Unity 6.7 ile gelecek; o sürüm çıkınca tekrar değerlendirilir. [SSR önizleme](https://discussions.unity.com/t/preview-of-screen-space-reflections-for-urp/1721494)

### Faz 2: Gerçek araç fiziği (L)
Referans araç: **Sprinter L3H2 Tourer 319 CDI** ([ultimatespecs](https://www.ultimatespecs.com/de/car-specs/Mercedes-Benz/153861/Mercedes-Benz-Sprinter-2019-L3H2-Tourer-319-CDI.html))

| Parametre | Değer |
|---|---|
| Güç / tork | 140 kW @ 3800 dev/dk · 450 Nm @ 1500 dev/dk |
| Azami hız | 151 km/s |
| Boş ağırlık | ≈ 2,5 t |
| Dolu ağırlık | ≈ 3,5 t **(tahmin)** |
| Dingil mesafesi | 4,325 m |
| İz genişliği | 1,73 m |
| Ölçüler (U × G × Y) | 6,97 × 1,99 × 2,63 m |
| Lastik | 245/65 R17 |
| Dönüş çapı | 16,1 m |
| Ağırlık merkezi | boş 0,85 m / dolu 0,95 m **(tahmin**; [NHTSA](https://crashstats.nhtsa.dot.gov/Api/Public/ViewPublication/809735): yüklü minibüste ~10 cm yükseliyor) |
| Vites (9G-Tronic) | 5,50 / 3,33 / 2,32 / 1,66 / 1,21 / 1,00 / 0,87 / 0,72 / 0,60 ([Wikipedia](https://en.wikipedia.org/wiki/Mercedes-Benz_9G-Tronic_transmission)) |

- Rigidbody + teker başına raycast yay-amortisör. Ağırlık aktarımı, yalpa ve dalış bundan kendiliğinden çıkar. [Örnek](https://gist.github.com/nothke/bc3b6aee1aaa4f0825bc2908ce318913)
- Brush lastik modeli: yüke duyarlı tutuş (Fz × μ) ve sürtünme dairesi. Magic Formula düşük hızda dengesiz, bu yüzden brush tercih ediliyor. [gdsim](https://lupine-vidya.itch.io/gdsim/devlog/677596/workshop-vi-brushing-up-and-misc-details-mirror)
- Tork eğrisi (1400–2400 dev/dk arası düz), otomatik vites, kalkışta debriyaj kayması. Ağır dizel hissini bu verir.
- Ackermann direksiyon, hıza göre direksiyon oranı ve direksiyonun kendiliğinden ortalanması.
- ABS (kayma > 0,15) ve ESC **(tahmin)**. Yüksek minibüsler devrilmeye yatkın, bu yüzden ESC inandırıcılık için önemli. [NTSB](https://www.ntsb.gov/safety/safety-studies/Pages/SR0203.aspx)
- Kod referansları (MIT): TLabVehiclePhysics, ArcadeCarPhysics.
- **Karar gerekiyor:** Arcade drift ve "virajın içine yatma" korunacak mı, yoksa simülasyona mı geçilecek? Öneri: fizik gerçekçi olsun, "Arcade yardımı" ayarıyla tutuş ve ESC artırılabilsin.
- **Doğrulama:** AutoShot'a fizik telemetrisi eklenir: 0–100 süresi, fren mesafesi, 16,1 m dönüş çapı testi.

### Faz 3: Ses (M)
- Yüklü ve yüksüz devir döngüleri arasında geçiş yapan motor sesi; VehicleNoiseSynthesizer (MIT) ya da mevcut sentezin geliştirilmesi. [Wwise yöntemi](https://audiokinetic.com/loop-based-car-engine-design-with-wwise-part-1)
- Kamera araç içindeyken AudioMixer snapshot'ı: 2–4 kHz low-pass, motor ve yol sesi öne çıkar **(tahmin)**.
- Ek katmanlar: lastik yuvarlanma ve kayma, hızın karesiyle artan rüzgâr, sürgülü kapı, bozuk para, "İnecek var!" sesi.
- Trafik araçlarına 3D ses ve Doppler, cadde yankısı, şehir ambiyansı (CC0 kayıtlar, indirmeden önce onay alınır).

### Faz 4: Malzeme ve modeller (L)
- **Cepheler:** Blender'da trim sheet (söve, pencere çerçevesi, sıva bandı, panjur) ve `building_tools` (MIT) ile gerçek apartman modelleri; UV'ler trim şeritlerine oturtulur.
- **Dokular:** Poly Haven ve ambientCG'den CC0 PBR dokular (asfalt, kaldırım taşı, sıva, kiremit). Tekrarı kırmak için detail normal ve dünya uzayında makro gürültü. [Shader Graph örnekleri](https://docs.unity3d.com/Packages/com.unity.shadergraph@17.0/manual/Shader-Graph-Sample-Production-Ready.html)
- **Decal'lar:** DBuffer (Albedo + Normal + MAOS) ile yağ lekesi, rögar kapağı, çatlak, asfalt yaması ve yol çizgisi; çizim mesafesi 60 m. [Decal](https://docs.unity.com/en-us/engine/6000.6/manual/visual-effects/decals/renderer-feature-decal/reference)
- **Blender'da bake:** `bpy.ops.object.bake(type='NORMAL')`. `type` açıkça verilmeli; `uv_layer` argümanı kullanılmamalı, Blender'ı çökertebiliyor. [Blender issue](https://projects.blender.org/blender/blender/issues/51501)
- **Diğer modeller:**
  - Blender'da çınar, servi ve palmiye (yaprak kartlı).
  - Doblo ve Şahin tarzı jenerik arabalar ve taksi; marka logosu ve birebir kopya yok.
  - Rigli insan modelleri + Quaternius CC0 animasyonları.
- **Dolmuş:** kir ve aşınma, güzergâh tabelası (ön cam ve tavan), plaka, iç mekânda kumaş dokusu.
  - Yapıldı (2026-11-27): şoför kabini. Hıza ve devire göre dönen ibreli iki gösterge, uyarı lambaları, kolon kapağı ve sinyal/silecek kolları, havalandırma ızgaraları, radyo, flaşör ve klima düğmeleri, torpido, defroster ızgarası, pedallar, para makinesi, nazar boncuğu, dönen dolmuş vantilatörü. Ön yan cam ön cama kadar uzatıldı (A direği ince). İç kamera gerçek göz noktasında, 10° aşağı bakıyor.
  - Ayrıntı turu (aynı gün): göstergelerde rakamlar, km/h ve x1000 yazıları, LCD'de kilometre ve vites; çift DIN radyo (CD yuvası, "FM1 98.4" yazan aydınlatmalı ekran, tırtıllı ses/ayar düğmeleri, BAND/SRC/AS/DISP, 1–6 hafıza tuşları, USB/AUX); piyano siyahı orta konsol ve krom çerçeve; flaşörde üçgen; klima panelinde mavi-kırmızı ısı skalası, 0–4 fan rakamları, A/C (yeşil LED)/REC/DEF; far düğmesi, sigorta kapağı, kontakta anahtar; yolcu tarafında üst raf (fiş koçanı, evrak), kabartma AIRBAG, kilitli alt torpido gözü; püsküllü bordo torpido halısı, mendil kutusu, kehribar tespih.

### Faz 5: Kamera hissi (S)
- Lerp yerine yay-amortisörlü takip kamerası: hızlanınca geride kalır, frenlenince öne kayar. [Forum](https://discussions.unity.com/t/smooth-follow-camera-will-always-lag-behind/767100)
- İleriye bakma (look-ahead), virajın içine dönme, hızla birlikte hafif geri çekilme ve FOV artışı. [UE blog](https://www.unrealengine.com/tech-blog/six-ingredients-for-a-dynamic-third-person-camera)
- Tümsekte süspansiyon sıkışmasından "travma" değeri hesaplanıp Perlin gürültüsüyle sarsıntı. Ya da Cinemachine 3 Impulse. [Cinemachine Impulse](https://docs.unity3d.com/Packages/com.unity.cinemachine@3.1/manual/CinemachineImpulse.html)
- Sürücü kamerasında gövde yalpasına gecikmeli kafa hareketi ve hafif yanal g eğilmesi (tasarım tercihi).
- Kameranın ağaç tepelerine girmesi sorunu da burada çözülür.

### Faz 6: Trafik, yayalar, dolmuş kültürü (L)
- **Takip modeli:** IDM, `a[1−(v/v0)^4 − (s*/s)²]`; T = 1,5 s, s0 = 2 m, b ≈ 2 m/s². Mevcut takip mantığının yerine geçer. [IDM](https://traffic-simulation.de/info/info_IDM.html)
- **Trafik ışıkları:** kavşak başına faz makinesi; kırmızı ışık IDM'e duran sanal bir öndeki araç olarak verilir. Kavşak rezervasyonuyla birlikte "araçlar birbirinin içinden geçiyor" sorunu biter. Şerit değiştirme (MOBIL) sonra eklenir.
- **Yayalar:** NavMesh (AI Navigation 2.0); yaya geçitlerinde NavMeshLink, ışığa bağlı geçiş. [AI Navigation](https://docs.unity3d.com/Packages/com.unity.ai.navigation@2.0/manual)
- **Dolmuş davranışları** ([Wikipedia](https://en.wikipedia.org/wiki/Dolmu%C5%9F), [turkeytravelplanner](https://turkeytravelplanner.com/trans/LocalTransport/Dolmush.html)):
  - mavi "D" duraklar
  - durak dışında el kaldırıp çağıran yolcular
  - "İnecek var!" ya da "Müsait bir yerde…" diyerek inme isteği
  - elden ele öne iletilen ücret ve geri gelen para üstü
  - ön camda güzergâh tabelası
  - İstanbul tarzı ayakta yolcu seçeneği
- **Sokak donanımı (KGM)** ([KGM yaya geçidi](https://www.kgm.gov.tr/SiteCollectionDocuments/KGMdocuments/Trafik/IsaretlerElKitabi/YayaGecidi.pdf)):
  - mavi kare B-14a "Yaya Geçidi" levhası, çizgilerden 0,5 m önce
  - sarı-siyah boyalı bordürler
  - simit arabası (İstanbul'un güneş panelli yeni tasarımı), büfeler, Türkçe dükkân tabelaları

### Faz 7: Hava ve günün saati (M)
- **Yağmur:** VFX Graph yağmur damlaları, global "ıslaklık" değeri, Shader Graph Weather örneğinin Wet/Puddles/Ripples parçaları, su birikintisi decal'ları. [Weather](https://docs.unity3d.com/Packages/com.unity.shadergraph@17.0/manual/Shader-Graph-Sample-Production-Ready-Weather.html)
- **Gündüz/akşam/gece:** APV Lighting Scenario'ları çalışma anında karıştırılır; sokak lambaları ve dükkân ışıkları gece yanar. [APV senaryoları](https://docs.unity3d.com/Manual/urp/probevolumes-bakedifferentlightingsetups.html)
- **Farlar:** cookie'li spot ışık, Lens Flare (SRP), hacimsel huzme için CristianQiu (MIT; URP'de yerleşik hacimsel sis yok).

### Faz 8: Performans (sürekli)
- Hedef: GTX 1660 / RTX 3050 sınıfı, 1080p, 60 FPS **(tahmin)**.
- Binalar ve ağaçlar için Mesh LOD (import sırasında otomatik); LOD Group sadece seviyeye göre malzemenin değiştiği yerlerde. [Mesh LOD](https://docs.unity3d.com/Manual/lod/mesh-lod-introduction.html)
- Trim sheet ve atlaslarla daha az malzeme; mipmap streaming.
- Her fazın sonunda Profiler ölçümü alınıp `docs/` altına not edilir.

## Önerilen sıra
1. **Faz 0 + Faz 1:** ışık ve render. En hızlı ve en görünür kazanç; sonraki her ekran görüntüsünü de etkiliyor.
2. **Faz 2 + Faz 3:** fizik ve ses birlikte, çünkü motor sesi devir ve yükten besleniyor.
3. **Faz 5:** kamera. Fizik değişince kamera da yeniden ayarlanmalı.
4. **Faz 4:** malzeme ve modeller. En uzun iş; Blender MCP ile parça parça.
5. **Faz 6:** trafik ve yaşam.
6. **Faz 7:** hava ve gece.

## Senden karar beklenenler
1. Fizik ne kadar arcade, ne kadar simülasyon olacak? (Faz 2)
2. CC0 asset indirmeye (Poly Haven / ambientCG / ses kayıtları) genel onay veriyor musun, yoksa her paket için ayrı ayrı mı soralım? `CLAUDE.md`'deki "harici asset yok" kuralı buna göre güncellenir.
3. Hedef donanım ve FPS: önerilen GTX 1660 sınıfı 1080p60 uygun mu?
4. Şehir hep aynı mı kalacak (bake edilmiş tek sahne), yoksa ileride rastgele/daha büyük şehirler mi olacak? Bu, Faz 1'deki mimariyi belirliyor.

## Açık bilgi boşlukları
- Resmî Mercedes datasheet'i bulunamadı: ağırlık merkezi, diferansiyel oranı ve manuel vites oranları doğrulanmadı.
- KGM şerit çizgisi ölçüleri kontrol edilemedi: ana standart PDF'i 10 MB'tan büyük olduğu için indirilemedi.
- Sürücü kafa hareketi ve hız–FOV eşlemesi için yetkili bir kaynak yok; bunlar tasarım tercihi.
