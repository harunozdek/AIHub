# Spec 0014 — İzlenen uygulamalar: "Uygulama ekle" formunun kaldırılması (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0014-plan.md`
- Source: sohbet isteği "izlenen-uygulamalar sayfasında servis ekeleme adımını kaldır onu başka bir yerde yapacagız" (harun.ozdek, 2026-11-27); triage: CHANGE (0005'in ekleme akışı, 0012'nin ve 0013'ün ekran düzeni değişir).
- Design: yok. Tasarım bağlantısı verilmedi; mevcut ekran stili korunur, görsel uydurulmaz. Doğrulama önce/sonra ekran görüntüleriyle yapılır (S-6).
- Supersedes (yalnızca "İzlenen uygulamalar" ekranındaki ekleme yolu; ekleme yeteneği ve kuralları sistemde kalır):
  - 0005 R-2: "Giriş yapmış her kullanıcı izlenen uygulama ekler" ifadesinin panelde bu ekrandan yapılması.
  - 0005 User experience: akıştaki "Kullanıcı 'Uygulama ekle' formunu açar…" adımı; boş durumdaki "'Uygulama ekle' yolu"; "'Uygulama ekle' … formlarının durumları" maddesinin ekleme formuna ait kısmı ("Düzenle" formu aynen kalır).
  - 0005 AC-2: ekleme ve aynı ServiceName reddinin bu ekranda yapılması.
  - 0005 AC-11: 200 uygulama sınırı mesajının bu ekranda gösterilmesi (sınırın kendisi geçerlidir).
  - 0005 AC-12: "Ekleme … yalnızca klavyeyle tamamlanır" ifadesinin ekleme kısmı.
  - 0012 CB-2: "'Uygulama ekle' formu bölümlerin üstünde, bugünkü yerinde kalır."
  - 0012 CB-6: "Açık 'Uygulama ekle' … formu … güncelleme sırasında kaybolmaz" ifadesinin ekleme formuna ait kısmı ve "Ekleme … listeye hemen yansır" ifadesinin ekleme kısmı.
  - 0012 PB-1: "AC-2: ekleme ve aynı ServiceName reddi" maddesi.
  - 0013 CB-1: "Bölüm 'Uygulama ekle' formunun altında" ifadesi; grafik artık sayfa başlığının altındadır.
  - 0013 CB-3: "Ekleme … sonra grafik de değişir" ifadesinin ekleme kısmı.
- Clarify kararları (harun.ozdek, 2026-11-27), S-1…S-7 önerilerle kabul edildi:
  - **S-1:** Form şimdi kaldırılır. Ekleme yeteneği ve kuralları sistemde korunur. Eklemenin yeni yeri ayrı bir spec'tir; o gelene kadar panelden uygulama eklenemez.
  - **S-2:** Satırdaki "Düzenle" ve "İzlemeden çıkar" kalır.
  - **S-3:** Boş durumda yalnızca "Henüz izlenen uygulama yok" yazar; olmayan bir forma yönlendirme yapılmaz.
  - **S-4:** 200 uygulama sınırı mesajı bu ekrandan kalkar; sınır sistemde geçerlidir.
  - **S-5:** "Durum dağılımı" grafiği sayfa başlığının hemen altına çıkar; Ayakta ve Down bölümleri onun altında aynen devam eder.
  - **S-6:** Tasarım bağlantısı yok.
  - **S-7:** 0013 backlog'undaki G-2 (yoklamada "Uygulama ekle" formunun korunması testi) bu spec ile konusuz kalır ve kapanır.
- Self-critique kararları (harun.ozdek, 2026-11-27), önerilerle kabul edildi: **E-1** test kaldırma yalnızca Supersedes satırlarıyla eşleşerek (Out of scope); **E-2** görünmeyen ekleme yolu da kalmaz (CB-1); **E-3** test verisinin hazırlanma yolu plana kalır; **E-4** split gerekmez.
- Spec onayı: harun.ozdek, 2026-11-27.

## Intent
Operasyon ekibi izlenen uygulamaların eklenmesini ileride başka bir yere taşıyacak; "İzlenen
uygulamalar" ekranı yalnızca izleme ve satır üzerinde düzenleme ya da izlemeden çıkarma için kalır.
Bu değişiklikle ekrandaki "Uygulama ekle" formu kaldırılır; ekran sayfa başlığı, durum dağılımı
grafiği ve Ayakta/Down bölümleriyle başlar. Uygulama eklemenin yeni yeri bu spec'in konusu değildir;
o gelene kadar panelden uygulama eklenemez. İzleme, düzenleme, izlemeden çıkarma ve Down uyarısı
bugünkü gibi çalışır.

## Changed behavior
- [ ] CB-1 — **Form yok:** "İzlenen uygulamalar" ekranında "Uygulama ekle" formu, ServiceName ve sağlık
  adresi giriş alanları ve "Uygulama ekle" düğmesi yoktur. Bu ekranda uygulama eklemenin bir yolu
  (düğme, bağlantı, klavye kısayolu) yoktur. Bu, uygulama listesinin dolu, boş, yükleniyor ve
  "Durum güncellenemedi" hâllerinin hepsinde geçerlidir. Panelde ekranda görünmeyen ama çağrılabilen
  bir ekleme yolu da kalmaz; sistemdeki ekleme yeteneği ve kuralları yeni ekleme yeri için kalır
  (PB-3; self-critique E-2).
- [ ] CB-2 — **Yerleşim:** En az bir izlenen uygulama varsa ekran yukarıdan aşağı şu sıradadır: sayfa
  başlığı "İzlenen uygulamalar", "Durum dağılımı" bölümü, Ayakta ve Down bölümleri. Başlık ile
  "Durum dağılımı" arasında başka bir öğe yoktur (Down uyarısı tüm ekranlardaki yerinde kalır). Geniş
  ekranda ve dar ekranda (320 px) bu sıra aynıdır; hiçbir öğe taşmaz.
- [ ] CB-3 — **Boş durum:** Hiç izlenen uygulama yoksa ekranda sayfa başlığı ve "Henüz izlenen uygulama
  yok" yazar. Bir forma, düğmeye ya da başka bir ekrana yönlendiren açıklama metni yoktur. "Durum
  dağılımı" ile Ayakta ve Down bölümleri görünmez (0013 CB-4, 0012 CB-4).
- [ ] CB-4 — **Klavye ve ekran okuyucu:** Uygulama varken, Tab sırasında üst menü ve Down uyarısından
  sonra ulaşılan ilk öğe bir uygulama satırının "Düzenle" düğmesidir; arada bir giriş alanı ya da
  düğme yoktur. Ekran okuyucu "Uygulama ekle" adlı bir form ya
  da düğme bulmaz. Otomatik erişilebilirlik denetimi dolu ve boş hâlde WCAG 2.1 AA ihlali bulmaz.

## Preserved behavior
- [ ] PB-1 — **Satır işlemleri:** "Düzenle" (sağlık adresi değiştirme, alan yanında doğrulama hataları,
  kaydedilince listeye hemen yansıma) ve "İzlemeden çıkar" (onay, onaylanınca listeden ve grafikten
  hemen kalkma) 0005 ve 0012'deki gibidir. Açık "Düzenle" formu ve "İzlemeden çıkar" onayı 10 saniyelik
  güncellemede kaybolmaz (0012 CB-6).
- [ ] PB-2 — **İzleme ekranı:** Durum simgeleri, Ayakta ve Down bölümleri (sıralama, başlık sayıları,
  bölümlerin boş durumları, gösterilen bilgiler), 10 saniyelik güncelleme, "Durum güncellenemedi" notu
  ve Down'a giriş/çıkış duyuruları 0012 CB-1…CB-7'deki gibidir. "Durum dağılımı" grafiği yeri dışında
  0013 CB-1…CB-5'teki gibidir.
- [ ] PB-3 — **Kayıtlı uygulamalar ve kurallar:** Daha önce eklenmiş uygulamalar ve AIHub'ın kendi kaydı
  (0008) izlenmeye devam eder. Denetim kuralları, aynı ServiceName'in iki kez izlenememesi ve 200
  uygulama sınırı sistemde aynen geçerlidir; bu spec bu kuralları gevşetmez ya da kaldırmaz.
- [ ] PB-4 — **Yetki, durumlar, diğer ekranlar:** Oturumsuz kullanıcı ekranı göremez (0005 AC-1);
  ilk açılıştaki yükleniyor ve hata ("yeniden dene") durumları, Down uyarısı (her ekranda) ve
  dashboard'un "İzlenen uygulamalar" bölümü (0006 AC-5, 0007 CB-3) bugünkü gibidir.

## Out of scope
- Uygulama eklemenin yeni yeri (ayrı bir spec). O gelene kadar panelden uygulama eklenemez; izlemeden
  çıkarılan bir uygulama da panelden yeniden eklenemez. Bu bilinçli olarak kabul edilmiştir (S-1).
- Ekleme yeteneğinin ve kurallarının sistemden kaldırılması (ServiceName tekliği, adres kuralları,
  200 sınırı); bunlar yeni ekleme yeri için korunur.
- "Düzenle" ve "İzlemeden çıkar" işlemlerinin değişmesi ya da başka bir yere taşınması.
- Dashboard'da ya da üst menüde değişiklik; panelin üst menüsünün 320 px'te yatay taşması (ayrı CHANGE).
- "Durum dağılımı" grafiğinin görünümünde, yerinin dışında herhangi bir değişiklik.
- **Testler (self-critique E-1):** Yalnızca yukarıdaki Supersedes satırlarında listelenen davranışların
  testleri kaldırılabilir ya da yeniden yazılabilir; her biri planda ilgili Supersedes satırıyla
  eşleştirilir. Ekleme kurallarının (ServiceName tekliği, adres kuralları, 200 sınırı) testleri sistem
  düzeyinde kalır; hiçbir test gevşetilmez.
- Split: gerekmedi (tek yetenek, 4 CB + 4 PB; self-critique E-4).

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots)
- [ ] Spec moved to `specs/done/` (immutable there)
