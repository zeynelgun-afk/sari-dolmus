/* Huzurevleri Mahallesi (OSM relation 13103840) tamamı + 150 m pay. Sınırın kutusu
   37.0271922,35.2709587,37.0550316,35.2914604; pay 150 m = 0.001357° enlem, 0.001688° boylam.
   İndirme: 2026-12-06, maps.mail.ru Overpass aynası. Veri © OpenStreetMap katkıda bulunanlar, ODbL 1.0. */
[out:json][timeout:180][bbox:37.025835,35.269271,37.056389,35.293148];
(
  way[highway]; way[building]; rel[building];
  way[landuse]; rel[landuse]; way[leisure]; rel[leisure]; way[natural]; rel[natural];
  way[amenity]; rel[amenity]; way[shop]; way[railway]; way[waterway]; way[man_made]; way[bridge]; way[tunnel];
  node[natural=tree]; node[highway]; node[crossing]; node[public_transport]; node[railway];
  node[shop]; node[amenity]; node[leisure]; node[tourism]; node[healthcare]; node[office]; node[craft];
)->.a;
.a out body;
.a >;
out skel qt;
way.a[highway]->.h;
rel(bw.h)[type=route];
out body;
