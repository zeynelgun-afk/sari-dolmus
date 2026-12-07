# Hazır (CC0) modeller — araştırma, indirme ve inceleme

Tarih: 2026-12-06. Onay: Zeynel 2026-12-06'da hazır ücretsiz model kullanımına izin verdi; koşul **CC0** (kamu malı,
hiçbir hak saklı değil, atıf zorunlu değil) olması ve kaynak/lisansın burada yazılması.

İndirilenler Unity projesinin **dışında**, `assets-staging/` altında duruyor. 2026-12-07'ye kadar Unity projesine hiçbir şey
kopyalanmamıştı; o gün şoför kolları oyuna girdi (aşağıda "Oyunda kullanılanlar"). Önizlemeler `assets-staging/previews/`, inceleme betikleri ve ham ölçümler (JSON) `assets-staging/_inceleme/`.

## Oyunda kullanılanlar (2026-12-07)

| Oyundaki dosya | Nereden | Lisans | Nasıl üretildi |
|---|---|---|---|
| `unity/SariDolmus/Assets/Resources/Models/DriverArms.fbx` (şoförün kolları ve elleri, iç kamerada) | Quaternius **Universal Base Characters [Standard]** → `Base Characters/Unity/Superhero_Male_FullBody.fbx` (gövde, iskelet) ve **Universal Animation Library [Standard]** → `Unity/UAL1_Standard.fbx` içindeki `Driving_Loop` klibi (yalnız duruş olarak) | CC0 1.0 (quaternius.com ve itch.io sayfaları + zip içindeki lisans dosyaları; aşağıdaki tablo) | `blender/make_driver_arms.py`: gövde `Driving_Loop`'un orta karesiyle pozlanır, bu poz dinlenme pozu yapılır, kollar dışındaki her şey silinir, üst kol ve ön kola kumaştan bir gömlek kolu (deriden 1,1 cm dışarıda kopya) eklenir; doku yok, iki düz renk (`Skin`, `Sleeve`). 4.658 üçgen, 65 kemikli iskelet (yalnız kol/el kemiklerinin ağırlığı var). |

| `unity/SariDolmus/Assets/Resources/Models/Moto.fbx` içindeki `Rider` ve `RiderArms` (kurye modunda motosiklet sürücüsü, 2026-12-07) | Aynı iki Quaternius paketi: **Universal Base Characters [Standard]** → `Superhero_Male_FullBody.fbx` (gövde) ve **Universal Animation Library [Standard]** → `UAL1_Standard.fbx` içindeki `Driving_Loop` klibi (yalnız oturuş pozu olarak) | CC0 1.0 (yukarıdaki satırla aynı kaynaklar) | `blender/make_moto.py`: gövde `Driving_Loop`'un orta karesiyle oturtulur, gövde 10°+8° öne eğilir, Blender IK ile bilekler gidon tutamaklarına, ayak bilekleri basamağa çekilir; poz mesh'e pişirilir (FBX'te iskelet yok), üçgenler yarıya indirilir (Decimate 0,5), kemiğe göre beş düz renk verilir (`Jacket`, `Pants`, `Glove`, `Shoes`, `Skin`); kask (kabuk, vizör, çene) betikte üretilir. Kollar ve eldivenler ayrı obje (`RiderArms`): kask kamerasında görünür. Motosiklet, arka kutu ve "SARI PAKET" yazısı tamamen betikle üretilir (hazır model yok, aşağıda "1. Kurye motosikleti"). Toplam 13.591 üçgen (sürücü 4.610 + kollar 2.172). |

| `unity/SariDolmus/Assets/Resources/Models/People.fbx` (yakındaki yayalar ve yolcular, 2026-12-07) | Poly Pizza, Quaternius hesabı: **Man** (`HMnuH5geEG`), **Man in Suit** (`mQnGoME1ez`), **Woman** (`AQsd9ngvKU`), **Woman Casual** (`jpKRgGDxhk`), **Woman in Dress** (`zMyPlQXBzq`); dosyalar `assets-staging/polypizza-quaternius-humans/` | CC0 1.0 (her modelin Poly Pizza sayfası, aşağıdaki lisans tablosu) | `blender/make_people.py`: her gövdenin kendi `Walk` animasyonundan eşit aralıklı 8 kare ve `Idle`'ın ilk karesi statik mesh'e pişirilir (iskelet ve animasyon FBX'e girmez), 1,75 m'ye ölçeklenir, +y'ye çevrilir, malzemeler renk rollerine (`PSkin`, `PShirt`, `PPants`…) birleştirilir; Unity her kişiyi kendi renkleriyle boyar (`People/Person.cs`). 1.786–2.776 üçgen. glb'deki iskeletsiz `Icosphere` atılır. Bina ve sokak parçaları (`BuildingKit.fbx`, `StreetKit.fbx`) hazır model değil, tamamen betikle üretildi. |

- Lisans metinleri: `unity/SariDolmus/Assets/ThirdParty/Quaternius/` (CC0 atıf istemez; kaynağı belli olsun diye duruyor).
- Kaynak dosyalar git'te değil (`assets-staging/`, `.gitignore`'da). FBX'i yeniden üretmek için bu iki dosya gerekir; betik varsayılan olarak `assets-staging/` altındaki yollarını kullanır (`--ubc`, `--ual` ile değiştirilebilir).
- Unity tarafı: `Vehicle/DriverArms.cs` (iki kemikli ters kinematik, direksiyonla dönen tutuş, sinyal/korna uzanması). Unity'deki içe aktarma: `ModelImportRules` → Generic iskelet, animasyon yok.

## Sonuç (önce)

| İhtiyaç | Öneri | Durum |
|---|---|---|
| 1. Kurye motosikleti + sürücü | **Hazır CC0 model yok.** Motosiklet ve kurye çantası (top box) Blender betiğiyle yapılmalı; sürücü için aşağıdaki yaya modellerinden biri + kask (Blender) | bulunamadı |
| 2. Yayalar | **Quaternius insanları (Poly Pizza, CC0)**: 12 karakter, iskeletli, Walk/Idle/Run animasyonlu, 1.786–6.634 üçgen | indirildi, incelendi |
| 3. Şoför kolları | **Quaternius Universal Base Characters + Universal Animation Library**: kollar gövdeden kesilir, "Driving_Loop" pozu hazır | indirildi, poz denendi (Blender'da) |
| 4. Sokak mobilyası | **Quaternius sokak parçaları (Poly Pizza, CC0)**: sokak lambası, trafik ışığı, bank, çöp kutusu/konteyner, bariyer; + Downtown City MegaKit'ten bollard (direk), rögar kapağı, ızgara | indirildi, incelendi; durak (otobüs durağı) yok |
| 5. Bina parçaları | **Downtown City MegaKit (Standard)**'tan seçme parçalar (klima dış ünitesi, metal pencere, kapı, dükkân camı) + Poly Haven **kepenk** + Quaternius çanak anten ve klima | indirildi, incelendi; balkon yok |
| 6. Trafik araçları | **Quaternius Cars (Poly Pizza, CC0)**: taksi, 2 binek, SUV (2.954–3.294 üçgen) + kamyonet | indirildi, incelendi |

Toplam indirme yaklaşık 384 MB (sınır ~500 MB). Açılmış hâliyle `assets-staging/` diskte yaklaşık 840 MB tutuyor.

`assets-staging/` `.gitignore`'da; commit'e girmez.

## Lisans tablosu

Bütün lisanslar **kaynak sayfanın kendisinde** okundu (2026-12-06). "Lisans metni" sütunu sayfada yazdığı gibidir.

| Paket (klasör) | Yazar | Kaynak (resmî) | Lisans metni (sayfada) | İndirme | Dosyalar |
|---|---|---|---|---|---|
| Downtown City MegaKit [Standard] (`quaternius-downtown-city-megakit/`) | Quaternius | https://quaternius.com/packs/downtowncitymegakit.html → https://quaternius.itch.io/downtown-city-megakit | quaternius.com: "License CC0" (creativecommons.org/publicdomain/zero/1.0 bağlantısı); itch.io: "Asset license: Creative Commons Zero v1.0 Universal"; zip içindeki `License_Standard.txt`: "CC0 1.0 Universal (CC0 1.0) Public Domain Dedication" | 2026-12-06, itch.io (adını-sen-koy fiyat, 0 $) | `Downtown City MegaKit[Standard].zip` (234.753.092 bayt; sha256 `SOURCES.txt`'te), 153 model × (Unity FBX, Unreal FBX, glTF) + 36 doku; tam liste `FILES.txt` (691 dosya) |
| Universal Base Characters [Standard] (`quaternius-universal-base-characters/`) | Quaternius | https://quaternius.com/packs/universalbasecharacters.html → https://quaternius.itch.io/universal-base-characters | quaternius.com: "License CC0"; itch.io: "Creative Commons Zero v1.0 Universal"; `License_Standard.txt`: CC0 1.0 | 2026-12-06, itch.io | `Universal Base Characters[Standard].zip` (128.968.391 bayt), 2 gövde (Superhero erkek/kadın), 8 saç/kaş, dokular; `FILES.txt` (112 dosya) |
| Universal Animation Library [Standard] (`quaternius-universal-animation-library/`) | Quaternius | https://quaternius.com/packs/universalanimationlibrary.html → https://quaternius.itch.io/universal-animation-library | quaternius.com: "License CC0"; itch.io: "Creative Commons Zero v1.0 Universal"; `License.txt`: CC0 1.0 | 2026-12-06, itch.io | `Universal Animation Library[Standard].zip` (15.904.933 bayt): `UAL1_Standard.fbx`, `UAL1_Standard_RM.fbx` (kök hareketli), aynılarının `.glb`'si; `FILES.txt` |
| Quaternius insanları (`polypizza-quaternius-humans/`) | Quaternius (Poly Pizza hesabı "Quaternius") | https://poly.pizza/m/&lt;kimlik&gt; (12 model, kimlikler `SOURCES.txt`'te) | Her model sayfasında: "CC0 1.0" | 2026-12-06, `static.poly.pizza/<ResourceID>.glb` | 12 `.glb` (`FILES.txt`) |
| Quaternius sokak parçaları (`polypizza-quaternius-street-props/`) | Quaternius | https://poly.pizza/m/&lt;kimlik&gt; (17 model) | Her model sayfasında: "CC0 1.0" | 2026-12-06 | 17 `.glb` |
| Quaternius arabaları (`polypizza-quaternius-cars/`) | Quaternius | https://poly.pizza/m/&lt;kimlik&gt; (5 model) | Her model sayfasında: "CC0 1.0" | 2026-12-06 | 5 `.glb` |
| Poly Haven (`polyhaven-props/`) | rollershutter_door ve rollershutter_window_01: "MP"; plastic_monobloc_chair_01: Kuutti Siitonen | https://polyhaven.com/a/rollershutter_door, https://polyhaven.com/a/rollershutter_window_01, https://polyhaven.com/a/plastic_monobloc_chair_01 | https://polyhaven.com/license: "Our assets are all licensed as CC0, which is effectively Public Domain" | 2026-12-06, `api.polyhaven.com` → `dl.polyhaven.org` (glTF, 1k doku) | her biri `.gltf` + `.bin` + 3–4 doku (`SOURCES.txt`, `FILES.txt`) |

Poly Pizza model kimlikleri ve adları (hepsi yazar Quaternius, lisans "CC0 1.0"):
- İnsanlar: kZ3DmIoGip Casual Character, gKLBoRsyKe Hoodie Character, JFrLIKqvCH Business Man, Yg2bQZO6Hj Worker,
  7pn3R6hPvE Farmer, HMnuH5geEG Man, mQnGoME1ez Man in Suit, jpKRgGDxhk Woman Casual, qJ2gsTUBHL Animated Woman,
  nIItLV9nxS Animated Woman (elbiseli), zMyPlQXBzq Woman in Dress, AQsd9ngvKU Woman.
- Sokak: nFwrlcLvM5 Street Light, Wp6Eh4r9VX Streetlight (çift kollu), Bq1Qj4DAre Streetlight, apWcPbwhlq Traffic Light,
  lg9AKWejnF Traffic Light (kollu), jLxjFxFRpw Bench, XSwahu252t Trashcan (tekerlekli), vlVx279xut Trashcan,
  PKsbolkZSr Dumpster, cM3aJPU9NS Traffic Barrier, amFuyE3IF6 Air Conditioner, OuHQCigiUR Antenna (çanak),
  Fbdg52kqJ6 Roof Antenna, EipzkrS9nG Window Large, n88WAcjzTv Window Small, mWkgWyrCfM Package, l1zv4LaA4I Glove.
- Araçlar: x43lOScTpN Taxi, Cz6yDaUcM9 Car, unqqkULtRU Car, xsMtZhBkxL SUV, cXw6oiFtZ8 Truck.

Not: Poly Pizza'da Quaternius'un iki modeli ("Suit" sOUciDsoVV ve kadın "Worker" E8079Ahx7k) **CC-BY 3.0** yazıyor
(Quaternius'un kendi sitesinde aynı paket CC0 olsa da). Sayfadaki lisansa uyuldu, bu ikisi indirilmedi.

## İhtiyaç başına öneri

Ortak notlar (bütün paketler için):
- **Eksen:** glTF/GLB dosyaları Blender'a ön yüzü **−Y**'ye bakarak giriyor (önizlemelerde ve ayak/burun yönü
  ölçümünde doğrulandı). Projenin Blender sözleşmesi ön = **+Y** (`blender/CLAUDE.md`). Yani glTF'ten gelen her model
  Blender'da Z ekseni etrafında **180° çevrilmeli**, sonra projenin FBX ayarlarıyla (`axis_forward="-Z"`, `axis_up="Y"`,
  `bake_space_transform=True`, `FBX_SCALE_ALL`) dışa aktarılmalı. Quaternius'un "FBX (Unity)" dosyaları (UBC, UAL)
  Blender'a ön yüzü **+Y**'ye bakarak giriyor; bunlarda çevirme gerekmiyor.
- **Yol:** Hazır dosyayı doğrudan `Assets/` içine atmak yerine, mevcut düzene uygun bir `blender/import_cc0.py` betiği:
  kaynağı içe al → ölçek ve yön düzelt → malzeme adlarını projenin sözleşmesine çevir (`Paint`, `TailLight`, `Glass`, …) →
  `Assets/Resources/Models/<Ad>.fbx` olarak dışa aktar. Böylece "modeller betikle üretilir" kuralı kaynak dosya
  değiştiğinde de tekrarlanabilir kalır.
- **Malzeme:** Unity tarafında malzemeyi `MatLib` ile kur (shader adı yazma kuralı). Quaternius Poly Pizza modelleri
  dokusuz, malzeme başına tek renk → `MatLib.Make(renk)` / `MatLib.Flat` doğrudan karşılar. Downtown City MegaKit ve
  Poly Haven dokulu (PBR, fiziksel tabanlı malzeme): ORM dokusu (R = ortam gölgesi, G = pürüzlülük, B = metal; Unreal
  düzeni) URP Lit'in beklediği "metal (R) + pürüzsüzlük (A)" haritasına çevrilmeli (pürüzsüzlük = 1 − pürüzlülük);
  ortam gölgesi ayrı harita olarak verilir. Normal haritaları: MegaKit'in ana `Textures/` klasöründekiler OpenGL düzeninde
  (Unity için doğru), `Unreal-Normals/` kullanılmamalı. Poly Haven'da `nor_gl` = OpenGL, doğru olan.
- **Ölçek:** Bazı Poly Pizza modelleri gerçek boyda değil (aşağıda her biri için ölçülen boy ve gereken çarpan var).

### 1. Kurye motosikleti (125 cc) + sürücü — hazır CC0 yok

**2026-12-07 durumu:** motosiklet ve arka kutu `blender/make_moto.py` ile betikte yapıldı (aşağıdaki öneriye göre; kask da betikte), sürücü Quaternius CC0 gövdesinden (yukarıda "Oyunda kullanılanlar"). Bu tarihte yeni bir CC0 scooter araması yapılmadı; 2026-12-06'daki sonuç geçerli kabul edildi.

Aranan yerler ve sonuç:
- Poly Pizza: "scooter / motorcycle / moped / motorbike" aramalarında çıkan 14 motosiklet/scooter modelinin **hepsi
  CC-BY 3.0** (atıf zorunlu). Aşağıda "atıf gerektirenler" listesinde.
- Sketchfab (API araması, "indirilebilir" süzgeci): scooter/motosiklet/moped/kurye aramalarında 518 sonuç (504 farklı
  model); hiçbiri CC0 değil (sonuçların 456'sı CC-BY, gerisi NC/SA/"Free Standard"). Sketchfab indirmesi zaten hesap ister.
- OpenGameArt (3D + CC0 süzgeci): iki sonuç, ikisi de uygun değil (fütüristik "Fancy Motorcycle", 1972 Harley FLH).
- Kenney Car Kit, Quaternius'un 85 paketi: motosiklet yok.
- itch.io "Simple scooter" (styloo): sayfada "Creative Commons Zero v1.0 Universal" yazıyor ama **en az 3 $ ödemeli**
  ve Vespa tipi; para harcamak senin onayını gerektirdiği için indirilmedi. Kurye çantası da yok.

Blender'da betikle yapılacak (`blender/make_moto.py` önerisi, mevcut `make_car.py` sözleşmesiyle):
- Gövde: 125 cc "scooter/underbone" (Türkiye'de kuryelerin çoğu Honda Activa/PCX, Mondial, Kuba tipi). Hedef
  2.000–4.000 üçgen, düz renk malzemeler.
- Unity'nin isimle arayacağı parçalar: `Wheel_F`, `Wheel_R` (göbekte origin), `Handlebar` (gidon ekseninde origin,
  dönüş için), `Paint` (örnek başına boyanır), `TailLight` (fren lambası), `Glass` (far camı), `Seat_Rider` ve
  `Seat_Rider_Hands_L/R` empty'leri (sürücü kalçası ve el tutma noktaları).
- Kurye çantası (top box): yaklaşık 45 × 45 × 40 cm kutu, ayrı `TopBox` objesi ve `TopBoxPrint` malzemesi (yemek/kargo
  firması yerine kodla üretilen kurgusal logo dokusu), Adana plakası (01 …).
- Sürücü: aşağıdaki yaya modellerinden biri (örneğin Worker / Casual Character, 62 kemikli iskelet) Blender'da oturur
  poza alınır ya da Unity Humanoid ile UAL "Driving_Loop"/"Sitting_Idle_Loop" uygulanır; kask Blender'da basit
  yarım küre + vizör olarak `Head` kemiğine bağlanır. Hazır CC0 kask bulunmadı (Poly Pizza'daki kasklar CC-BY ya da
  askerî/fantastik).

### 2. Yayalar — Quaternius insanları (Poly Pizza)

Önizlemeler: `previews/humans__*.png` (yürüme pozunda). Hepsi dokusuz, düz renkli malzemeler (5–11 malzeme),
oyunun temiz düşük-poligon görünümüne uyuyor; giysiler sıradan (tişört, kapüşonlu, takım elbise, iş yeleği, elbise,
tulum) — egzotik değil.

| Model | Üçgen (Blender'da sayıldı) | Boy | İskelet | Animasyonlar |
|---|---|---|---|---|
| Casual Character (erkek) | 5.776 | 1,81 m | 62 kemik (parmaklı) | 24: Idle, Idle_Neutral, Walk, Run, Wave, Interact, … (silah/yumruk olanlar da var) |
| Hoodie Character (genç erkek) | 6.206 | 1,82 m | 62 | 24 |
| Business Man (takım elbise) | 6.634 | 1,81 m | 62 | 24 |
| Worker (baret + yelek) | 5.240 | 1,82 m | 62 | 24 |
| Farmer (şapka + tulum; yaşlıca köylü) | 5.476 | 1,81 m | 62 | 24 |
| Animated Woman (elbiseli) | 6.108 | 1,80 m | 62 | 24 |
| Animated Woman (tişört + pantolon) | 6.424 | 1,81 m | 62 | 24 |
| Man (tişört) | 1.851 | 4,81 m → ölçek ≈ 0,37 | 31 kemik | 11: Idle, Walk, Run, **Sitting**, Standing, Clapping, … |
| Man in Suit (kır saçlı, yaşlı) | 2.057 | 4,81 m → ≈ 0,37 | 31 | 11 |
| Woman Casual | 2.776 | 4,63 m → ≈ 0,36 | 31 | 11 |
| Woman (ceketli) | 2.004 | 4,62 m → ≈ 0,36 | 31 | 11 |
| Woman in Dress | 1.786 | 4,65 m → ≈ 0,36 | 31 | 11 |

(Poly Pizza sayfasındaki üçgen sayıları bizim sayımdan düşük; tabloda Blender'ın saydığı yazıyor.)

Öneri: 31 kemikli hafif seri (1.786–2.776 üçgen) kalabalık yayalar için, 62 kemikli seri yakından görülen yolcular
için. İkisi de mevcut `Person` sınıfının zaten beklediği `Resources/Models/Person` yoluna takılabilir.

Unity'ye geçiş:
- **Humanoid uyumsuz (olduğu gibi):** İki iskelette de `Foot.L/R` kemiği `LowerLeg`'in altında değil, kök kemiğe bağlı
  (ters kinematik düzeni). Unity Humanoid ayağın baldırın çocuğu olmasını ister; bu dosyalar olduğu gibi **Generic**
  (genel) iskelet olarak alınmalı ve kendi Walk/Idle animasyonları kullanılmalı. Bu, yayalar için yeterli.
  Humanoid gerekirse (UAL animasyonlarını paylaşmak için) Blender'da ayak kemiği baldıra yeniden bağlanıp animasyonlar
  yeniden pişirilmeli (bake). Quaternius'un Drive'daki asıl paketlerinde ("Ultimate Modular Men/Women", ayrı
  "Humanoid Rig" klasörü var) bu iş hazır, ama Drive "kota aşıldı" hatası verdiği için indirilemedi (aşağıda).
- 31 kemikli seri 100 kat ölçekli bir iskeletle geliyor; Blender'da boy 4,6–4,8 m ölçüldü → ≈ 0,37 ile küçült ve uygula.
- Malzeme adları (`Skin`, `Hair`, `Shirt`, `Pants`, …) Unity'de `MatLib` ile yeniden boyanabilir; mevcut `Person`
  renk paletleri (`Skins`, `Shirts`, `Pants`, `Hair`) bu adlara eşlenebilir.

Riskler / eksikler:
- **Başörtüsü, bıyık, yaşlı kadın, çocuk yok.** Mevcut kodla yapılan insanda bunlar var; Blender'da başörtüsü ve bıyık
  ek parçası (kafa kemiğine bağlı) yapılmalı.
- 62 kemikli setin animasyonlarının yarısı silah/kavga; kullanılmayacak klipler içe aktarımda atılmalı.
- Otobüste oturma: 31 kemikli sette "Sitting" var, 62 kemikli sette yok (Humanoid'e çevrilirse UAL'ın
  Sitting_Idle_Loop'u kullanılabilir).
- Unity'de içe aktarma ve Generic animasyon **denenmedi** (Unity açılmadı).

### 3. Şoför kolları — UBC gövdesi + UAL "Driving_Loop"

Hazır CC0 "birinci şahıs kolları" bulunamadı. En iyi yol: **Universal Base Characters**'ın erkek gövdesinden ön kol +
eller kesilir, **Universal Animation Library**'nin "Driving_Loop" animasyonu (direksiyon tutma) poz olarak kullanılır.

- `Superhero_Male_FullBody.fbx` (Unity FBX): 14.318 üçgen (gövde 12.566 + kaş 984 + göz 768), boy 1,82 m, 65 kemik,
  Unreal "mannequin" adlandırması (`upperarm_l`, `lowerarm_l`, `hand_l`, parmaklar 3'er boğum) → Unity Humanoid
  otomatik eşlemesine uygun (Unity'de **denenmedi**). Dokular 2048², açık (`T_Superhero_Male_Ligh.png`) ve koyu ten
  seçeneği, normal ve pürüzlülük haritası.
- Ön kol + el bölgesi: **3.986 üçgen** (iki kol; omuzdan itibaren bütün kol 4.578). Blender'da ağırlık sayımıyla ölçüldü.
- UAL Standard: 43 animasyon; işe yarayanlar: `Driving_Loop`, `Walk_Loop`, `Walk_Formal_Loop`, `Idle_Loop`,
  `Idle_Talking_Loop`, `Sitting_Enter/Idle_Loop/Exit/Talking_Loop`, `Jog_Fwd_Loop`. İki sürüm: `_RM` kök hareketli,
  diğeri değil. İskelet UBC ile aynı adlı, animasyon doğrudan uyuyor (Blender'da uygulandı).
- Deneme önizlemesi: `previews/driver_arms_UBC_male_UAL_Driving_eye.png` (şoför gözünden) ve `_side.png`. Eller
  direksiyon tutar pozda, kollar çıplak.
- Yapılacak: kolları kes → **gömlek/ceket kolu** ekle (Blender'da kol üstüne kalınlaştırılmış kopya ya da Poly Pizza
  Business Man'in ceketli kolu; onun ön kol + el bölgesi 2.002 üçgen, dokusuz) → iskeletle birlikte FBX. Unity'de el
  kemikleri direksiyona iki kemikli ters kinematikle (Animation Rigging "Two Bone IK" ya da küçük bir betik) bağlanır,
  direksiyon dönünce eller onu izler.
- Risk: "Superhero" gövdesi kaslı; ön kol + elde fark azdır ama kısa kollu gömlekle pazı görünür → uzun kol öner.
- **Yapıldı (2026-12-07):** `blender/make_driver_arms.py` + `Vehicle/DriverArms.cs` (yukarıda "Oyunda kullanılanlar"). Gömlek kolu
  Business Man'den değil, kolun kendi derisinin 1,1 cm dışarıda kopyasından; doku yerine düz renk. Unity Humanoid
  kullanılmadı: iskelet Generic, eller kendi iki kemikli IK'mızla direksiyona bağlanıyor (Animation Rigging paketi yok).

### 4. Sokak mobilyası — Quaternius parçaları (Poly Pizza) + MegaKit propları

Önizlemeler: `previews/props__*.png`, `previews/dcmk_props.png`.

| Parça | Üçgen | Ölçülen boyut (en × derinlik × yükseklik) | Not |
|---|---|---|---|
| Street Light (nFwrlcLvM5, tek kol) | 324 | 0,42 × 2,09 × 5,65 m | 8–9 m direk için ≈ 1,5 ile büyüt; ana cadde lambası |
| Streetlight (Wp6Eh4r9VX, çift kol) | 664 | 1,35 × 1,19 × 2,65 m | refüj (orta şerit) lambası; ≈ 3,4 ile büyüt |
| Streetlight (Bq1Qj4DAre) | 526 | 0,18 × 0,67 × 2,87 m | ≈ 2,8 ile büyüt; ara sokak |
| Traffic Light (apWcPbwhlq, direk + sokak tabelası) | 849 | 1,51 × 1,51 × 4,66 m | ABD tipi sarı kafa ve "E 11 St" tabelası: Türkiye için tabela kaldırılmalı, kafa rengi gri/siyah |
| Traffic Light (lg9AKWejnF, kollu) | 1.369 | 5,34 × 1,92 × 4,66 m | aynı not |
| Bench (jLxjFxFRpw) | 376 | 0,67 × 0,24 × 0,32 m | gerçek boyun ≈ 1/2,7'si; ≈ 2,7 ile büyüt |
| Trashcan (XSwahu252t, tekerlekli yeşil) | 739 | 1,22 × 1,59 × 2,21 m | ≈ 0,5 ile küçült |
| Trashcan (vlVx279xut, silindir) | 380 | 0,76 × 0,76 × 1,07 m | ≈ 0,8 |
| Dumpster (PKsbolkZSr, konteyner) | 302 | 2,44 × 1,30 × 2,03 m | belediye çöp konteyneri yerine; ≈ 0,65 |
| Traffic Barrier (cM3aJPU9NS) | 364 | 1,56 × 0,78 × 0,80 m | yol çalışması bariyeri |
| MegaKit Prop_Bollard (direk) | 190 | 0,22 × 0,23 × 0,89 m | gerçek boy; dokulu |
| MegaKit Prop_ManholeCover / Prop_Drain | 118 / 10 | 0,93 m çap / 0,59 m | rögar kapağı, yağmur ızgarası (yere yapışık) |
| MegaKit Prop_Planter_Single / Sidewalk_Planter | 118 / 598 | 2,0 × 2,0 × 0,6 m / 1,97 × 1,77 × 0,51 m | çiçeklik |

Dönüşüm: Quaternius parçaları tek renkli malzeme ya da 512² küçük atlas (`Zombie_Atlas.png`, trafik ışığı ve
bariyerde) kullanıyor; atlas dokusu GLB'nin içinde gömülü. Lamba başlığındaki `Light` malzemesi Unity'de `MatLib.Emissive`
ile gece yanacak şekilde kurulmalı.

Eksikler: **otobüs/dolmuş durağı (sundurma) CC0 bulunmadı** — kodda zaten `StopModel` var; o kalmalı. Türk trafik
işaretleri (levhalar) hiçbir pakette yok; mevcut kodla üretilen levhalar kalmalı.

### 5. Bina parçaları — MegaKit seçmeleri + kepenk + çanak anten/klima

Önizlemeler: `previews/dcmk_windows_doors.png`, `previews/dcmk_buildings.png`, `previews/polyhaven__*.png`.

Downtown City MegaKit (Standard) 2 m ızgaralı, 3 m kat yüksekliğinde modüler; Boston/New York tuğla binaları için
yapılmış. Tuğla duvar ve pencere modülleri (`Brick_*`) Adana apartmanına benzemiyor; **yalnız** şunları öneriyorum:

| Parça | Üçgen | Boyut | Kullanım |
|---|---|---|---|
| Prop_ACUnit (klima dış ünitesi) | 136 | 0,89 × 0,35 × 0,60 m | cepheye örneklenir (instancing); dokulu |
| Metal_Window_Half / Metal_FullWindow | 312 / 210 | 2,0 × 0,23 × 3,0 m | alüminyum/PVC doğrama yerine (kat modülü) |
| Metal_FirstFloor_Window | 156 | 2,0 × 0,26 × 3,0 m | zemin kat dükkân camı |
| Door_2 / Door_3 (camlı kapı) | 186 / 278 | 1,0 × 0,2 × 2,2 m | apartman giriş kapısı |
| Stairs_Rails_Metal_Straight_1 | 168 | 1,94 × 1,0 × 1,0 m | balkon korkuluğu için malzeme kaynağı (deneme) |
| Poly Haven rollershutter_door (kepenk) | 1.104 (temiz + grafitili iki sürüm, 552'şer) | 3,08 × 0,30 × 2,40 m | dükkân kepengi — çok "Türk sokağı"; 1k doku |
| Poly Haven rollershutter_window_01 | 1.104 (iki sürüm) | 5,10 × 0,30 × 1,85 m | geniş vitrin kepengi |
| Poly Haven plastic_monobloc_chair_01 (plastik sandalye) | 3.356 | 0,64 × 0,63 × 0,88 m | çay ocağı/dükkân önü; üçgeni fazla, Blender'da ≈ 800'e indirilebilir |
| Quaternius Air Conditioner (amFuyE3IF6) | 946 | 1,04 × 0,77 × 0,69 m | dokusuz klima, ≈ 0,8 ile küçült |
| Quaternius Antenna (OuHQCigiUR, çanak anten) | 412 | 0,62 × 0,66 × 0,73 m | balkon/çatı çanak anteni; gerçek boya yakın |
| Quaternius Roof Antenna | 492 | 1,41 × 1,43 × 3,54 m | çatı anteni |
| Quaternius Window Large / Small | 372 / 132 | 1,83 × 0,14 × 1,70 m / 0,93 × 0,14 × 1,24 m | beyaz çerçeveli düz pencere (PVC'ye benziyor) |

Dönüşüm: MegaKit dokuları 2048² ve ORM düzeninde (yukarıdaki ortak not). Bir bina için MegaKit'in 6 doku seti
(her biri 3 harita, toplam 142 MB PNG) gerekmez; seçilen parçalar `T_MetalConcrete_*`, `T_Ornaments_*` (klima) ve
`T_Trim_*` kullanıyor. Pencerelerdeki `MI_FakeInterior` malzemesi Source sürümündeki özel gölgelendiriciye (shader)
dayanıyor; Standard sürümde yalnız düz bir iç mekân resmi (`T_lit_interior_*.png`, 512²) var — Unity'de mevcut
`FacadeLife`/cam malzemesiyle değiştirilmeli.

Eksikler: **balkon (çıkma + korkuluk) hazır yok**, Blender'da betikle yapılmalı (Adana apartmanlarının en belirgin
öğesi). Tam binalar (`Building_Small_1` 18.344, `Building_Medium_2_001` 25.612, `Building_Large_2` 45.122 üçgen)
hem üslup hem üçgen sayısı yüzünden önerilmiyor.

### 6. Trafik araçları — Quaternius Cars (Poly Pizza)

Önizlemeler: `previews/cars__*.png`.

| Model | Üçgen | Boy × en × yükseklik | Parçalar | Malzemeler |
|---|---|---|---|---|
| Taxi (x43lOScTpN) | 3.278 | 4,22 × 1,81 × 1,31 m | gövde 1.598, arka tekerlekler tek obje 840, ön tekerlekler ayrı 420'şer | Black, Grey, **Yellow**, Windows, Headlights, TailLights |
| Car (Cz6yDaUcM9, sedan) | 2.954 | 4,22 × 1,81 × 1,18 m | aynı düzen | …, **Blue**, … |
| Car (unqqkULtRU, hatchback) | 3.124 | 3,31 × 1,64 × 1,15 m | aynı düzen | …, **LightBlue**, … |
| SUV (xsMtZhBkxL) | 3.294 | 4,21 × 2,11 × 1,53 m | aynı düzen | …, **White**, … |
| Truck (cXw6oiFtZ8, kasalı kamyonet) | 7.474 | 5,26 × 2,71 × 2,88 m | gövde 3.650 + tekerlekler | tek 512² atlas (`Zombie_Atlas.png`), Headlights, BrakeLight |

Gerçek ölçüde, dokusuz, oyunun araç sözleşmesine kolay çevrilir: gövde rengi malzemesini (Yellow/Blue/White…) `Paint`,
`TailLights`'ı `TailLight`, `Windows`'u `Glass` diye yeniden adlandır; ön tekerlekleri `Wheel_FL/Wheel_FR` yap;
**arka tekerlekler tek obje** (`*_BackWheels`) — `Wheel_RL/RR` olarak ikiye ayrılmalı ve origin'ler göbeğe alınmalı.
Mevcut kodla üretilen arabalardan (`make_car.py`) çok farklı değil; değişim kazancı orta. Kamyonet atlası "zombi"
temalı (paslı/kirli) — ticari araç olarak uygunsa kullanılır, değilse `make_van.py` kalsın.

Türkiye'ye özgü eksikler: sarı taksi kapı yazısı/tepe lambası, plaka, Doblo/Transit tipi hafif ticari ve minibüs yok.

## Kullanılmayanlar

Atıf gerektiriyor (CC-BY 3.0, Poly Pizza sayfasında yazan) — **indirilmedi, kullanılmıyor**:
- Motosiklet/scooter: "Motorcycle" (5_MTCnqfUTr, cFvmALDjMKw, dse64pqMKAR) ve "Scooter" (9RqkkBOPNtd, eHdEFPwUfCt,
  fPLXByG4Vx5) — Poly by Google; "Scooter" aQ_Us04oiz1 ve "Motorcycle" 0lBe-ApqJs4 — jeremy; "low poly scooter"
  awXCP7LUcz6 — Thomas Saint Pierre (s1pierro); "Vespa" blGLclvvdEM — Jasmine Roberts; "Scooter" 5FDNl4MP9H3 — Julien
  Savoie; "Scooter" 3vLV1QtLFP — MiniPoly; "Motorcycle, Suzuki SV650" 1yfyze7uGxS — Paul Spooner; "Motorcycle"
  bBbozwADWnS — Corentin Fatus.
- İnsan: "Suit" sOUciDsoVV ve "Worker" E8079Ahx7k — Quaternius (Poly Pizza'da CC-BY 3.0 yazıyor); "OLDMAN" — Jack
  Harrison; "Retail Worker", "Food Worker" — J-Toastie.

CC0 ama ücretli: "Simple scooter" — styloo (itch.io, en az 3 $). Para harcama onayı gerektirdiği için alınmadı.

CC0 ama üslup uymadığı için alınmadı: Kenney Car Kit, City Kit (Roads), Animated Characters (oyuncak/çizgi film
görünümü; Kenney sayfasında "CC0 License" yazıyor); Polygonal Mind insanları (Poly Pizza, CC0, iri kafalı karikatür).

İndirilemedi (Google Drive "Quota exceeded" — dosya sahibinin günlük indirme kotası doldu; küçük License.txt bile
inmedi, iki deneme 2026-12-06 akşamı): Quaternius'un kendi sitesindeki **Ultimate Modular Men**, **Ultimate Modular
Women** (ikisinde de ayrı "Humanoid Rig" klasörü var) ve **Cars** paketleri. Cars paketinin taksi/sedan/SUV'si Poly
Pizza'dan zaten alındı. Modular Men/Women'ın Humanoid sürümü yayalar için daha iyi olurdu; ileride Drive kotası
açılınca `assets-staging/_inceleme/gdget.py` ile yeniden denenebilir (lisans: quaternius.com pack sayfasında "CC0").

## Doğrulanan / doğrulanmayan

Yapıldı (bu makinede, 2026-12-06):
- Her paketin lisansı kaynak sayfada okundu; zip'lerin içindeki lisans dosyaları da CC0 diyor.
- Zip'ler yol kaçağına (`..`, mutlak yol) karşı tarandı (temiz), her biri kendi `extracted/` klasörüne açıldı;
  içlerinden hiçbir şey çalıştırılmadı.
- Blender 4.5.15 arka planda (`--factory-startup`, betikler indirme klasörlerinin dışında) her modeli açtı: üçgen,
  malzeme, doku, iskelet, animasyon, boyut ve yön ölçüldü; önizleme PNG'leri üretildi ve tek tek bakıldı.
- UAL `Driving_Loop` animasyonu UBC erkek gövdesine Blender'da uygulandı (kemik adları birebir tuttu).

Yapılmadı / doğrulanmadı:
- **Unity'de hiçbir şey denenmedi** (başka ajan performans işi yapıyordu): Humanoid otomatik eşleme (UBC/UAL), Generic
  animasyon içe aktarımı, malzeme dönüşümü, ölçek — hepsi teorik.
- Poly Pizza'daki dosyaların Quaternius'un kendi paketleriyle birebir aynı olduğu karşılaştırılmadı (Drive kapalıydı).
- Kurye motosikleti, kask, kurye çantası, balkon, durak için hazır model yok; Blender'da yapılacak, başlanmadı.
