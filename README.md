# Sarı Dolmuş

Adana'da, Çukurova'nın Huzurevleri Mahallesi'nde (İTİMAT 4 hattı) dolmuş sürdüğün 3B bir oyun. Yolcu al, durağında indir, kasayı doldur. Trafiğe, ışıklara ve yayalara dikkat et.

## İndir ve oyna (Windows)
- [Son sürüm](../../releases/latest) sayfasından `SariDolmus_Kurulum_x.y.z.exe` dosyasını indirip çalıştır. Kurulum yönetici izni istemez.
- Kurulu oyun açılışta yeni sürüm olup olmadığına bakar. Varsa menüde "Güncelle" çıkar.

## İndir ve oyna (Linux)
- [Son sürüm](../../releases/latest) sayfasından `SariDolmus_Linux_x.y.z.tar.gz` dosyasını indir, açıp `./SariDolmus.x86_64` ile çalıştır. Vulkan destekli bir ekran kartı sürücüsü gerekir.
- Repodan kurmak (uygulama menüsüne de ekler): `tools/install-linux.sh <açılan_klasör>`. Kaldırmak: `tools/install-linux.sh --remove`.
- Linux sürümünde oyun içi güncelleme yok; yeni sürümü aynı yolla indirip kur.

## Tuşlar
- W A S D: sür
- Boşluk: el freni
- C: kamera
- H: korna
- Z / X: sol / sağ sinyal
- F: dörtlü
- N: gün saati
- K: hava
- M: harita
- B: sanayi (mağaza)
- G: görüntü kalitesi
- Esc: duraklat

## Geliştirme
- Unity 6 (6000.6.9f1) + URP; proje `unity/SariDolmus/`.
- Modeller Blender scriptleriyle üretilir (`blender/`). Dokular ve sesler kodla üretilir; harici asset dosyası yok.
- Ayrıntılı notlar `CLAUDE.md`, `unity/CLAUDE.md` ve `docs/` altında.
- **Klonladıktan sonra ışık bake'i** (`Assets/Generated` repoda yok, ~520 MB):
  - Hayali şehir: `SariDolmus.EditorTools.CityBake.BuildAndBake` (~10 dk).
  - Gerçek harita: `SariDolmus.EditorTools.OsmBake.Bake` (~40 dk, D3D12).
  - Gerçek harita bake'siz de oynanır, sadece ışık daha düz olur. Hayali şehir sahnesi bake'li kopyaya bağlı: CityBake çalıştırılmadan şehir boş görünür.

## Harita verisi
Gerçek harita OpenStreetMap verisinden üretilir: © OpenStreetMap katkıda bulunanlar, [ODbL 1.0](https://www.openstreetmap.org/copyright). Türetilmiş harita dosyası (`unity/SariDolmus/Assets/Resources/Map/`) aynı lisansla paylaşılır. Dükkân ve marka adları oyunda kullanılmaz, yalnızca türleri yazılır.
