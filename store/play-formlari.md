# Play Console formları: yanıtlar (Sarı Dolmuş 1.0.0, Android)

Hazırlandı: 29 Aralık 2026. Yanıtlar koddaki duruma göre; paketin izin listesi yayın AAB'sinden okunup bu dosyanın
sonuna yazılır. Paket adı `com.zeynelgun.saridolmus`, geliştirici hesabı kuruluş hesabı (Zeynel Abidin Gün).

## Uygulama kaydı
- Uygulama adı: **Sarı Dolmuş: Adana Sokakları** (varsayılan dil Türkçe – tr-TR). Cihazdaki ad "Sarı Dolmuş".
  Mağazada "Sarı Dolmuş Minibüs Simülatörü" (Keşkül Games) ve "Hat Sahibi: Sarı Dolmuş Oyunu" adlı başka oyunlar var
  (29 Ara 2026'da mağaza aramasında görüldü); karışmasın diye alt başlık "Adana Sokakları".
- Tür: **Oyun**, ücretsiz. Kategori: **Simülasyon**. Etiketler: sürüş simülasyonu / araç.
- İletişim e-postası: geliştirici hesabındaki adres. Web sitesi: https://finzora.ai (uygulama vitrini).
- Gizlilik politikası: https://zeynelgun-afk.github.io/sari-dolmus-privacy/

## Uygulama içeriği
| Form | Yanıt | Dayanak |
|---|---|---|
| Gizlilik politikası | yukarıdaki adres | Sayfa yayında (29 Ara, HTTP 200). |
| Uygulama erişimi | Tüm işlevler kısıtlama olmadan kullanılabilir | Giriş, hesap, kod yok. |
| Reklamlar | Hayır | Reklam SDK'sı yok. |
| İçerik derecelendirmesi | aşağıda | |
| Hedef kitle | 13–15, 16–17, 18+ | 13 altı seçilmez (Aileler politikası devreye girmesin). Mağaza girişi çocukların ilgisini istemeden çeker mi: Hayır. |
| Veri güvenliği | Veri toplanmıyor, paylaşılmıyor | Android sürümünde online oyun, sesli sohbet ve güncelleme denetimi kapalı; pakette internet ve mikrofon izni yok. Kayıt yalnız cihazda (`garaj.json`, PlayerPrefs). |
| Reklam kimliği | Kullanmıyor | Manifestte `AD_ID` yok. |
| Devlet uygulaması | Hayır | |
| Finans özellikleri | Yok | Oyun içi "TL" oyun parasıdır, gerçek para değil; satın alma yok. |
| Sağlık | Yok | |
| Haber uygulaması | Hayır | |

## İçerik derecelendirmesi (IARC anketi)
- Kategori: Oyun.
- Şiddet: **Evet, hafif.** Oyuncu dolmuşla yayaya çarparsa yaya düşer ve oyun biter; kan, yaralanma görüntüsü, ödül
  yok (çarpmak cezadır). Anket ayrıntı sorarsa: gerçekçi olmayan / hafif şiddet, insan karakterlere karşı, kan yok,
  ödüllendirilmiyor.
- Korku, cinsellik, küfür, uyuşturucu/alkol/tütün, kumar, kaba mizah: Hayır. (Yolcular "Nerede kaldın kaptan" gibi
  söylenir; küfür yok.)
- Kullanıcılar etkileşiyor mu / içerik paylaşıyor mu: **Hayır** (Android sürümünde online yok).
- Konum paylaşımı, dijital satın alma, kısıtsız internet: Hayır.
- Beklenen sonuç: PEGI 3 ya da 7. Sonucu anket verir; burada tahmin.

## Mağaza ayarları ve dağıtım
- Ülkeler: bütün ülkeler. Oyun dili Türkçe; İngilizce mağaza girişinde bu açıkça yazıyor.
- Cihaz türleri: telefon ve tablet. Chromebook, Android TV, Wear, Auto, XR: işaretlenmez (denenmedi).
- Cihaz süzgeci: manifestteki Vulkan 1.1 şartı + Android 10 (API 29) + yalnız arm64. Cihaz kataloğunda ayrıca
  RAM < 4 GB dışlama kuralı (oyun masaüstünde ~1,4 GB bellek kullanıyor).
- Yönetilen yayınlama: **AÇIK** bırakılır. Gerçek telefonda deneme yapılmadan mağazada kendiliğinden yayına girmesin;
  Zeynel dahili testten kurup dener, sonra "Yayınla" denir.
- Kanallar: önce dahili test (liste "Zeynel"), aynı paket üretim kanalına, incelemeye gönderilir.

## Mağaza girişi
- Metinler: `store/metin/tr-TR.md`, `store/metin/en-US.md`.
- Simge 512×512: `store/icon-512.png`. Özellik grafiği 1024×500: `store/feature-1024x500.png`.
- Telefon ekran görüntüleri (16:9, 1920×1080): `store/ekran-goruntuleri/`.
- Görseller oyunun kendi modellerinden Blender ile üretildi; yapay zekâ ile üretilmiş görsel yok.

## Paket (yayın AAB'sinden okundu, 30 Aralık 2026)
- Dosya: `Build/Android/SariDolmus-1.0.0.aab`, 133.631.348 bayt; SHA-256
  `ad34cfb64a1c803bc48e89e9eeb1325a3fdb9f23eba0f7384c45f8db7a3cf933`. Yükleme anahtarıyla imzalı.
- Sürüm 1.0.0, sürüm kodu 10000; en düşük Android 10 (API 29), hedef API 36; yalnız arm64-v8a; Vulkan 1.1 zorunlu.
- İzinler: yok (manifestte hiç `uses-permission` satırı yok).
- İndirme boyutu (bundletool, arm64 telefon): 107.550.925 bayt.
- Öykünücüde (Android 15, 1080×2400) bu paketle: temiz kurulum, ilk açılış, kontak, gerçek haritada yağmur,
  otomatik dokunmatik testi (`-sdTouchShots`) geçti. Gerçek telefonda denenmedi.

## Konsolda gerçekleşen (30 Aralık 2026)
- İçerik derecelendirmesi (IARC anketinin verdiği): ESRB Teen (13+), Brezilya 12+, bazı bölgelerde 16. Yukarıdaki
  "PEGI 3 ya da 7" tahmini tutmadı: yayaya çarpma "insana karşı şiddet" sayıldı.
- Ülkeler: tümü (178 hedef).
- Tacirlik beyanı: Evet.
- Telefon ekran görüntüleri: `store/ekran-goruntuleri/` içindeki ilk sekizi, bu sırayla.
- Yapay zekâ beyanı: simge ve özellik grafiği "yapay zekâyla oluşturuldu" diye etiketlendi (2048 ve Rafta'daki gibi);
  ekran görüntüleri oyunun kendi görüntüsü, etiketlenmedi.
- Dahili test: 1.0.0 (kod 10000) 30 Ara 02:16'da yayında, test listesi "Zeynel". Katılma bağlantısı:
  https://play.google.com/apps/internaltest/4700980878357274566
- Form faktörü: Google'ın kendiliğinden açtığı "Google Play Games on PC" kapatıldı (dokunmatik sürüm, bilgisayarda
  denenmedi). Android XR Google'ın varsayılanında kaldı.
- Yönetilen yayınlama: AÇIK (kurulum adımları bitmeden açılamıyor; mağaza girişi kaydedilince açıldı).
- Üretim: 1.0.0, tam kullanıma sunma, 177 ülke + dünyanın geri kalanı; 13 değişiklik 30 Ara 2026 ~02:25'te
  incelemeye gönderildi. Onaydan sonra Yayın özeti → "Yayınla" denmeden mağazada görünmez.
- İnceleme sonucu: Google 30 Ara 2026 ~02:55'te onayladı ("Son uygulama güncellemeniz onaylandı ve yayınlanmaya
  hazır"). Yayın özeti → "13 değişikliği yayınla" düğmesi açık; basılmadı (gerçek telefonda deneme bekliyor).
- Lansman öncesi rapor (Google'ın gerçek cihaz denemesi) dahili test yayınından 40 dakika sonra da oluşmadı; sayfa
  kapalı test kanalı öneriyor. Gerçek cihaz kanıtı yok.
- Onaydan sonraki ek denemeler (öykünücü, aynı paket): 3 GB bellekle (`-memory 3072`) dokunmatik test dizisinin
  bütün satırları beklenen değerde, oyun bellekten atılmadı (kullanım 1,59 GB, boşta kalan ~0,38 GB); masaüstü
  projesi Unity'de 0 hatayla derlendi.
- Yapılmadı: cihaz kataloğunda RAM < 4 GB dışlama (katalog ayrı bir hizmet sözleşmesi kabul ettiriyor; Zeynel'e bırakıldı).

## 1.0.1 (30 Aralık 2026)
- Neden: 1.0.0 onaylandıktan sonra üç görsel kusur düzeltildi (açılış ekranında palmiye gövdesi, kare kar taneleri,
  duruşta takip kamerasına giren lamba direkleri; commit 8e4dcc9, sürüm 3963c11). 1.0.0 mağazada hiç yayınlanmadı.
- Dosya: `Build/Android/SariDolmus-1.0.1.aab`, 133.668.809 bayt; SHA-256
  `9bc7b42549dfda9d3e9f6de613d95343d31a8e204dfaa4d7a1d2001194449960`. Sürüm kodu 10001. Konsol tarayıcıda birleştirilen
  dosyanın özetini yüklemeden önce aynı buldu.
- Dahili test: 1.0.1 30 Ara 10:18'de yayında (1.0.0'ın yerini aldı). Konsol uyarısı yalnız "kod gösterme dosyası yok"
  (1.0.0'daki ile aynı, zararsız).
- Üretim: 1.0.1, tam kullanıma sunma (%100), aynı paket kitaplıktan eklendi; sürüm notları 1.0.0 ile aynı ("ilk
  Android sürümü": 1.0.0 mağazaya hiç çıkmadığı için kullanıcının göreceği ilk sürüm bu). 30 Ara ~10:25'te incelemeye
  gönderildi; konsol önce hızlı denetim yapıyor ("en fazla 14 dakika"), geçince Google incelemesine kendiliğinden gider.
- Sonuç: gönderim 2 (30 Ara 10:20) en çok 17 dakika içinde "Yayınlanmaya hazır" oldu (Gönderim etkinliği sayfasından
  okundu, 10:37). Yayın özeti'ndeki "13 değişikliği yayınla" listesinde artık üretim satırı **1.0.1**; 1.0.0 listede
  yok. Yönetilen yayınlama açık, düğmeye basılmadı.

## 1.0.2 (30 Aralık 2026) — dahili test (üretime geçişi aşağıda, 2 Ocak 2027)
- Neden: Zeynel 1.0.1'i telefonda oynadı; iki geri bildirim: "direksiyonu kullanmak zor", "arkadaki rüzgar sesi çok
  rahatsız ediyor". Düzeltme commit f5fae11 (orantılı direksiyon; hava rüzgârı sesi 0,25 × Ortam sesi, döngü dikişsiz)
  ve e56a34a (Ayarlar → Oyun → Direksiyon: Yumuşak / Normal / Keskin).
- Dosya: `Build/Android/SariDolmus-1.0.2.aab`, 133.676.416 bayt; SHA-256
  `fbd361443a3f4d5f00ba17a37cad5263dfe364f9b4cf51a26a05d56045777f2b`. Sürüm kodu 10002. Konsol tarayıcıda birleştirilen
  dosyanın özetini yüklemeden önce aynı buldu. (12:14 derlemesi; hassasiyet ayarından önceki ilk derleme 3357a575…
  hiçbir yere yüklenmedi.)
- Deneme: yalnız öykünücüde (bundletool ile kuruldu, gerçek haritada dokunmatik test dizisinin bütün satırları tuttu,
  `touch: analog …` ve `feel 0/2` dahil; ayar sayfası ekran görüntüsüyle denetlendi, seçim yeniden açılışta kayıtlı).
  Gerçek telefonda denenmedi; ses dinlenerek ölçülmedi (öykünücü sessiz).
- Dahili test: Zeynel "tamam yükle" dedi; 1.0.2 30 Ara 12:24'te yayında (1.0.1'in yerini aldı). Uyarı yalnız "kod
  gösterme dosyası yok". Sürüm notu: "Direksiyon artık parmağını kaydırdıkça kırıyor; hassasiyetini Ayarlar'dan
  seçebilirsin. Rüzgâr sesi kısıldı." (+ en-US).
- Üretim: dokunulmadı. Onaylı bekleyen sürüm hâlâ 1.0.1 (bu düzeltmeler onda yok); 1.0.2'yi üretime koymak yeni
  inceleme ister ve Zeynel'in ayrı onayını bekler. "Yayınla"ya basılmadı.

## 1.0.2 üretime (2 Ocak 2027)
- Zeynel 2 Oca 2027'de "artık yayına alabiliriz canlıya", ardından "yayınlayabilirsin" dedi. Mağazaya ilk çıkan sürüm
  direksiyon ve rüzgâr sesi düzeltmeli olsun diye onaylı bekleyen 1.0.1 yayınlanmadı; üretim kanalında yeni sürüm
  (sürüm 3) açılıp kitaplıktan 10002 (1.0.2) eklendi, tam kullanıma sunma. Sürüm notu 1.0.0'daki ile aynı ("ilk Android
  sürümü", tr-TR + en-US): 1.0.0 ve 1.0.1 mağazaya hiç çıkmadı. Uyarı yalnız "kod gösterme dosyası yok".
- 2 Oca 2027 ~15:12'de incelemeye gönderildi ("1 değişikliği incelemeye gönder"); konsol önce hızlı denetim yapıyor
  ("en fazla 13 dakika"), geçince Google incelemesine kendiliğinden gider. Bu sırada Yayın özeti'nde "13 değişikliği
  yayınla" (1.0.1) duruyordu; basılmadı.
- Sonuç: hızlı denetim ~15:22'de geçmişti (Yayın özeti "Değişiklikleriniz şu anda inceleniyor"); 15:31'de okunduğunda
  1.0.2 "Yayınlanmaya hazır olan değişiklikler"deydi, listede 1.0.1 yoktu (gönderimden en çok 19 dakika sonra).
- **Yayın:** 2 Oca 2027 15:31'de "13 değişikliği yayınla" → "Değişiklikleri yayınla" denildi (Zeynel'in sözüyle).
  Yayın özeti: "Son yayınlanma tarihi: 2 Ocak 2027", bekleyen değişiklik yok. Üretim kanalı: Etkin, son sürüm
  10002 (1.0.2), 178 ülke/bölge, %100. Mağaza adresi 15:32'de açıldı (HTTP 200, başlık "Sarı Dolmuş: Adana
  Sokakları"): https://play.google.com/store/apps/details?id=com.zeynelgun.saridolmus
- Yönetilen yayınlama hâlâ AÇIK: sonraki her güncelleme onaydan sonra yine "Yayınla" ister.
- Denetlenmedi: mağazadan temiz kurulum (telefonda Play'den indirip açma), arama sonuçlarında görünme.

