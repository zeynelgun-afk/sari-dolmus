# Daha gerçekçi Sarı Dolmuş: araştırma ve öncelikli plan (2026-11-28)

Kullanıcı isteği: "oyun çok daha gerçekçi olsun, webde araştır". İlk yol haritası `docs/GERCEKCILIK_PLANI.md`'de; bu not, şu anki durumdan sonraki en çok etki eden adımları sıralar.

## Kaynaklardan çıkanlar

- **Işık, doku, ölçek ve malzeme birlikte çalışmalı.** Unity'nin "Creating Believable Visuals" rehberi gerçekçiliği dört ayağa dayandırır: dış mekân ışığı + sahne kurulumu, gölgelendirme (shading), post-processing. Tonemapping HDR ışığın doğru görünmesi için şart ([Unity Learn: Creating Believable Visuals](https://learn.unity.com/tutorial/creating-believable-visuals), [Spotlight Team best practices](https://unity.com/blog/engine-platform/spotlight-team-best-practices-making-believable-visuals-in-unity), [Unity Manual: Making believable visuals](https://docs.unity3d.com/2020.2/Documentation/Manual/BestPracticeMakingBelievableVisuals.html)).
- **URP bu işe uygun** (gerçek zamanlı + bake karışık ışık, yansıma probları, APV), ama hızlı bir şehir sürüşünde bütçe dikkatli yönetilmeli ([URP özellikleri](https://unity.com/features/srp/universal-render-pipeline), [Unity 6 URP ışık](https://docs-alpha.unity3d.com/Manual/urp/lighting-landing.html), [yüksek uçlu grafikte performans](https://unity.com/how-to/performance-optimization-high-end-graphics)).
- **Otobüs simülatörlerinde gerçekçiliği taşıyanlar:**
  - aracın ağırlığının hissedilmesi
  - mekanik ses: kapı açılınca dış sesin artması
  - tekrar etmeyen trafik
  - durumu fark eden yolcular
  - gün saati ve hava (yağmurda şemsiyeli yayalar)

  Eleştirilerin en çok vurduğu yerler robot gibi yolcular ve tekrar eden trafik ([PC Gamer: Bus Simulator 18](https://www.pcgamer.com/uk/bus-simulator-18-is-a-surprisingly-stressful-public-transport-sim), [GTPlanet incelemesi](https://gtplanet.net/bus-simulator-18-review), [Twinfinite incelemesi](https://twinfinite.net/reviews/bus-simulator-18-review/), [The Bus (Steam)](https://store.steampowered.com/app/491540/The_Bus), [Steam tartışması: OMSI 2 ses/fizik](https://steamcommunity.com/app/491540/discussions/0/3383914261416028416), [Prima Games](https://primagames.com/gaming/bus-simulator-18-review-for-pc)).
- **Ağaçlar:**
  - Gerçekçi ağaç = dallanan gövde + dal uçlarında alfa kesmeli yaprak kartları + rüzgârda dal/yaprak salınımı.
  - MIT lisanslı açık kaynak üreticiler var: Unity için MTree (rüzgâr, LOD, mesh birleştirme), Three.js için EZ-Tree (50+ parametre, rüzgâr yok). Klasik yöntem: Weber & Penn "Creation and Rendering of Realistic Trees".
  - Kaynaklar: [MTree](https://github.com/unitycoder/MTree), [EZ-Tree](https://github.com/dgreenheck/ez-tree), [CG Channel: EZ-Tree](https://www.cgchannel.com/2025/04/ez-tree-is-a-lightweight-free-open-source-tree-generator), [proctree](https://github.com/BKS-ProceduralGeneration/proctree), [Blender Modular Tree](https://extensions.blender.org/add-ons/modular-tree/), [80.lv: Godot ağaç üreticisi](https://80.lv/articles/free-procedural-low-poly-tree-generator-for-godot/).
  - Proje kuralı (harici asset yok, kod MIT olabilir) gereği yöntemi kendi `blender/make_trees.py`'mize uyguluyoruz; kod kopyalamıyoruz.

## Bu projede durum

Zaten var: Neutral tonemapping + renk düzeltme, bloom, motion blur, APV bake, 40 yansıma probu, gün saati/hava/mevsim, rüzgârda sallanan ağaçlar, eklemli yayalar, şemsiyeler, J10 fiziği, sentez motor sesi, iç kamerada low-pass.

## Öncelikli adımlar (etki / iş)

| # | Adım | Neden | İş |
|---|---|---|---|
| 1 | **Ağaçlar:** dallanan gövde, kabuk dokusu, dal uçlarında yaprak kümesi kartları, iki ton yaprak, gövde dibinde kök kabarması | Şehirde en çok göze batan şey bugünkü top/blob taçlar | Orta: `make_trees.py` |
| 2 | **Bina cepheleri:** trim sheet (pencere çerçevesi, söve, kepenk, klima, tabela), cepheye kirlilik/ıslaklık izi, çatı ekipmanı | Kaynaklar "malzeme + ölçek" diyor; tekdüze cephe yapay görünüyor | Büyük: `CityBuilder` + bake |
| 3 | **Yol detayı:** asfalt yamaları, rögar kapakları, kaldırım taşı kenar aşınması, yağmurda su birikintisi decal'ı | Yakın planda gerçekçiliği en çok artıran ucuz detay | Orta |
| 4 | **Ses:** kapı açıkken dış sesin yükselmesi, sokak ortamı (korna, uzak konuşmalar, martı), dolmuşun içindeki yolcu mırıltısı | Simülatör yorumlarında ses en çok anılan gerçekçilik ölçütü | Küçük-orta: `BusAudio` |
| 5 | **Trafik çeşitliliği:** 3-4 araç tipi (taksi, kamyonet, otobüs), renk/boy çeşidi, bazen yanlış park, korna çalan sürücü | "Hep aynı araçlar" en sık eleştiri | Orta: Blender + `Traffic` |
| 6 | **Yolcu davranışı:** dolmuş dolu ise el kaldıranın vazgeçmesi, sert frende yolcunun söylenmesi, inenin teşekkür etmesi, bekleyenlerin saate bakması | "Robot gibi yolcu" en sık eleştiri | Orta: `Mission` + `Voice` |
| 7 | **Kamera ve post:** hafif lens kiri/bloom, yağmurda ön camda damla + silecek, iç kamerada gösterge parlaması | Sürücü bakışını "kamera" yerine "göz" yapar | Orta |
| 8 | **Işık:** gece senaryosu için ayrı bake (şu an gündüz bake'i karartılıyor), SSAO'yu orta/yükseğe açmak | Gece sahneleri düz görünüyor | Büyük: bake |

İlk uygulanan: **1 (ağaçlar)**, 2026-11-28, `blender/make_trees.py`:
- çınar: özyinelemeli dallanan gövde, benekli kabuk dokusu, dal uçlarında dışa bakan loblu yaprak kartları, içte seyrek koyu kümeler
- servi: alev biçimli sütun
- palmiye: V katlı yapraklar, baklava desenli gövde

Rüzgâr salınımı ve mevsim renkleri Unity tarafında aynen çalışıyor (AutoShot: 124 ağaç, rüzgârda en çok 5,9°, kare süresi değişmedi).

Sonra, aynı gün, 4 → 6 → 3:
- **4 Ses:**
  - içeride yolcu mırıltısı
  - kapı açılınca sokak sesinin içeri girmesi
  - martı, gece cırcır böceği
  - ara sıra korna; duran dolmuşun arkasında bekleyen sürücünün kornası
- **6 Yolcu davranışı:**
  - sert fren, sert viraj ya da aşırı hızda söylenme
  - yumuşak yolculuğa bahşiş
  - bekleyenin saatine bakması
  - geç gelinince sitem
  - el kaldıranın yanından geçilince arkadan seslenme
- **3 Yol detayı:** rögar kapakları, yağmur ızgaraları, asfalt yamaları, yağmurda su birikintileri.

- **5 Trafik çeşitliliği:** Blender'da üretilen panelvan ve kamyonet trafiğe girdi; taksilerin yanında yaklaşık her dört araçtan biri hafif ticari.

- **7 Kamera (kısmen):** ön camda yağmur damlası ve kar tanesi, süpürdüğü yeri temizleyen silecekler. Lens kiri ve gösterge parlaması henüz yok.

- **2 Cepheler (bake'siz kısmı):**
  - tabelalarda Türkçe dükkân adları
  - balkonlarda çamaşır ipi, çanak anten, sardunya saksıları

Ayrıntılar `unity/CLAUDE.md`'de. Kalanlar:
- 2'nin bake gerektiren kısmı: cephe kiri ve trim dokusu
- 7'nin geri kalanı
- 8: gece bake'i
