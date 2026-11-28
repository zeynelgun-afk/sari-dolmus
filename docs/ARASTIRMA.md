# Gerçekçilik araştırması: Unity 6.6 (URP) + Blender

GitHub sayfaları ve API üzerinden 2026-11-27'de kontrol edildi (yıldız, son güncelleme, lisans). Hiçbir şey klonlanmadı ya da çalıştırılmadı. GPL lisanslı olanlar sadece fikir kaynağı; projeye kod olarak alınmamalı.

Genel tablo: yapay zekâ araçları (Unity/Blender MCP) ve URP görsel eklentileri güçlü ve güncel. Açık kaynak araç fiziği, trafik ve yaya sistemleri ise zayıf. Bu alanlarda paket eklemek yerine kodu referans alıp kendi sistemimizi yazmak daha doğru.

## Önce benimsenecek 8 şey
1. **[CoplayDev/unity-mcp](https://github.com/CoplayDev/unity-mcp)** (MIT, 16k★). Claude'un Unity Editor'ü doğrudan kullanmasını sağlar: sahne, obje, script, test, build. En yüksek kazanç bu.
2. **[blender-mcp](https://github.com/ahujasid/blender-mcp)** (MIT, 36k★). Açık Blender'da Python çalıştırır ve Poly Haven entegrasyonu içerir. Kurulum: `claude mcp add blender uvx mcp-for-blender`. Dikkat: telemetri varsayılan olarak açık (`DISABLE_TELEMETRY=true` ile kapanır), soketinde kimlik doğrulama yok (sadece localhost'ta kullan), keyfi kod çalıştırır.
3. **[EdyJ/blender-to-unity-fbx-exporter](https://github.com/EdyJ/blender-to-unity-fbx-exporter)** (MIT). FBX eksen ve ölçek sorununu çözer. Şu an bunun yerine `ModelImportRules` (bakeAxisConversion) ve `make_dolmus.py` içindeki dışa aktarma ayarları kullanılıyor; sorun çıkarsa bu eklentiye geçilir.
4. **Poly Haven API** (`api.polyhaven.com`, CC0) ve **ambientCG** (CC0). HDRI gökyüzü, PBR asfalt, sıva ve çatı dokuları. En az emekle en büyük görsel kazanç. Script ile indirirken özgün bir User-Agent gönderilmeli.
5. **[ranjian0/building_tools](https://github.com/ranjian0/building_tools)** (MIT, Blender 4). Kat, pencere, balkon ve çatı içeren apartman cepheleri; bpy'den çağrılabilir. Kutu binaların yerine geçer.
6. **Araç fiziği referansları:** [TLabVehiclePhysics](https://github.com/TLabAltoh/TLabVehiclePhysics) (MIT; Pacejka lastik modeli, şanzıman, debriyaj) ve [ArcadeCarPhysics](https://github.com/SergeyMakeev/ArcadeCarPhysics) (MIT; raycast süspansiyon, viraj denge çubuğu, Ackermann). Kendi Rigidbody + raycast aracımızı yazarken kod buralardan alınır. Trafik arabaları ucuz kinematik modelde kalır.
7. **Hava ve ışık:**
   - Shader Graph "Production Ready Weather" örneği: ıslak asfalt, su birikintisi, yağmur.
   - [jiaozi158 URP bulut ve gökyüzü](https://github.com/jiaozi158/UnityVolumetricCloudsURP) (MIT). Render Graph ile çalıştığı Unity 6.6'da doğrulanmalı.
   - [CristianQiu URP Volumetric Light](https://github.com/CristianQiu/Unity-URP-Volumetric-Light) (MIT).
8. **[VehicleNoiseSynthesizer](https://github.com/ATG-Simulator/VehicleNoiseSynthesizer)** (MIT). Devire ve yüke göre motor sesi üretir. Şu anki prosedürel motor sesinin yerine geçer.

## Alanlara göre
| Alan | Öneri | Not |
|---|---|---|
| Trafik | [mchrbn/unity-traffic-simulation](https://github.com/mchrbn/unity-traffic-simulation) (MIT) | Trafik ışığı grupları ve kavşak önceliği için referans. Bezier şeritlerimiz `com.unity.splines` paketine taşınabilir. |
| Yaya | `com.unity.ai.navigation` (resmi) | Kaldırım ve yaya geçidi NavMesh alanları. Kalabalık ağırlaşırsa [DotRecast](https://github.com/ikpil/DotRecast) (Zlib). |
| Animasyon | Quaternius Universal Animation Library (CC0) | Mixamo'suz, 120'den fazla klip. Yakın plan yolcular için ileride [MotionMatching](https://github.com/JLPM22/MotionMatching) (MIT). |
| Unity'de bina | [ProceduralToolkit](https://github.com/Syomus/ProceduralToolkit) (MIT) | Ürettiği mesh'lerde UV yok, dokulamak için ek iş gerekir. |

Kullanılmayacaklar: OSMTrafficSim, Sverchok, bcga, Blender-Asset-Creation-Toolset (hepsi GPL); SUMO2Unity (dış simülatör gerektirir); VPP Community Edition (sahnede tek araca izin verir).

## Render hattı
- **URP kullanılıyor** (proje Unity'nin URP-blank şablonundan kuruldu). Built-in RP, Unity 6.5'ten beri kullanımdan kalkıyor. HDRP artık yeni özellik almıyor.
- Render Graph fiilen zorunlu. Eski `Execute()` yolunu kullanan üçüncü taraf renderer feature'lar bozulur, bu yüzden her URP eklentisi 6.6'da denenmeli.
- Gerçekçilik bütçesi: Forward+ (çok sayıda far ve sokak lambası), Adaptive Probe Volumes, SSAO, bloom, tonemapping ve TAA/STP.

## Sıradaki adımlar (öneri)
1. Unity Hub'da lisansı etkinleştir ve projeyi aç. Oyunu oynayıp yönleri kontrol et: kapı sağda mı, trafik sağdan mı akıyor?
2. Blender'ı kur, `blender/build_all.ps1` ile dolmuş modelini üret.
3. unity-mcp ve blender-mcp'yi bağla (kendi onayınla).
4. Poly Haven HDRI ve PBR dokularıyla bulutlu ve ıslak şehir görünümünü kur.
5. Rigidbody + raycast tekerlekli gerçek araç fiziğine geç; drift ve yalpa ayarlarını koru.
6. Trafik ışıkları ve kavşak rezervasyonunu ekle. Böylece kavşakta arabaların birbirinin içinden geçmesi sorunu da çözülür.
