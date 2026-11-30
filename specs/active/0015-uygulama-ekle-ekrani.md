# Spec 0015 — İzlenen uygulama ekleme: ayrı "Uygulama ekle" ekranı (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0015-plan.md`
- Source: sohbet isteği "izlenen uygulama (servis) ekleme için yeni yer: 0014'te izlenen-uygulamalar ekranından kaldırılan 'Uygulama ekle' adımı başka bir yerde yapılacak" (harun.ozdek, 2026-11-30); 0014 Out of scope'taki "Uygulama eklemenin yeni yeri (ayrı bir spec)" maddesi; triage: CHANGE (panelde ekleme yolu geri gelir, yeri değişir; kurallar aynı kalır).
- Design: yok. Tasarım bağlantısı verilmedi; mevcut panel stili ve "Kullanıcılar" ekranındaki ekleme formu örnek alınır. Görsel uydurulmaz; doğrulama önce/sonra ekran görüntüleriyle yapılır (S-7).
- Supersedes:
  - 0014 S-1 ve Out of scope: "O gelene kadar panelden uygulama eklenemez; izlemeden çıkarılan bir uygulama da panelden yeniden eklenemez." Bu spec ile panelden ekleme yeniden mümkündür, yalnızca "Uygulama ekle" ekranından.
  - 0014 CB-1: "Panelde ekranda görünmeyen ama çağrılabilen bir ekleme yolu da kalmaz." Panelde tek bir ekleme yolu vardır, o da "Uygulama ekle" ekranındaki formdur; başka bir ekranda görünmeyen ama çağrılabilen bir ekleme yolu yine olmaz.
  - 0014 CB-1: "Bu ekranda uygulama eklemenin bir yolu (düğme, bağlantı, klavye kısayolu) yoktur." ifadesindeki "bu ekran", "İzlenen uygulamalar" ekranının içeriğidir; her ekranda görünen üst menüdeki "Uygulama ekle" bağlantısı bu kapsama girmez (self-critique E-1).
- Clarify kararları (harun.ozdek, 2026-11-30):
  - **S-1:** Ekleme ayrı bir "Uygulama ekle" ekranında yapılır; ekrana üst menüdeki "Uygulama ekle" bağlantısıyla gidilir.
  - **S-2:** Giriş yapmış her kullanıcı ekleyebilir (0005 R-2; panelde rol yok). Rol mekanizması daha sonra ayrı bir iş olarak yapılacak.
  - **S-3:** Formda bugünkü iki alan vardır: ServiceName ve sağlık adresi. Kurallar ve alan yanındaki mesajlar 0005'teki gibidir; yeni alan yoktur.
  - **S-4:** Başarılı eklemeden sonra kullanıcı aynı ekranda kalır: "<ServiceName> izlemeye alındı." mesajı ve "İzlenen uygulamalar" ekranına giden bağlantı görünür, form temizlenir.
  - **S-5:** 200 uygulama sınırı doluysa 0005 AC-11'deki neden bu ekranda gösterilir.
  - **S-6:** "İzlenen uygulamalar" ekranı yeni yere bağlantı vermez; 0014'teki düzeni aynen kalır.
  - **S-7:** Tasarım bağlantısı yok.
- Self-critique kararları (harun.ozdek, 2026-11-30), önerilerle kabul edildi: **E-1** üst menüdeki bağlantı 0014 CB-1'in kapsamı dışında (Supersedes); **E-2** reddedilen eklemede girilen değerler korunur (CB-3); **E-3** başarıdan sonra odak ServiceName alanına, hatadan sonra ilk hatalı alana gider (CB-4); **E-4** önceki mesaj bir sonraki eklemenin sonucuyla kalkar (CB-2, CB-3); **E-5** ekranın yükleniyor, boş ya da hata hâli yoktur, formun durumları sayılır (CB-1); **E-6** menüde etkin sayfa göstergesi yok (Out of scope); **E-7** test değişikliği yalnızca Supersedes satırlarıyla eşleşerek (Out of scope); **E-8** split gerekmez.
- Spec onayı: harun.ozdek, 2026-11-30.
- Spec düzeltmesi (BUILD, R-10; onay: harun.ozdek, 2026-11-30): CB-2'deki "ekleyen ve zamanla görünür (0005 AC-2)" ifadesi 0012'nin listesiyle çelişiyordu (liste ekleyeni ve eklenme zamanını göstermez); "Bilinmiyor durumuyla Ayakta bölümünde görünür; 0012'deki gibi ekleyen yazmaz" olarak düzeltildi.

## Intent
Operasyon ekibi, 0014'te "İzlenen uygulamalar" ekranından kaldırılan uygulama eklemeyi ayrı ve belirli
bir yerden yapmak istiyor; bugün panelden uygulama eklenemiyor, izlemeden çıkarılan bir uygulama da geri
alınamıyor. Bu değişiklikle üst menüye "Uygulama ekle" bağlantısı ve aynı adlı bir ekran gelir. Giriş
yapmış kullanıcı burada ServiceName ve sağlık adresi girerek uygulamayı izlemeye alır; kurallar bugünkü
gibidir. "İzlenen uygulamalar" ekranı, düzenleme ve izlemeden çıkarma değişmez; rol ayrımı yapılmaz.

## Changed behavior
- [ ] CB-1 — **Menü ve ekran:** Giriş yapmış kullanıcının üst menüsünde, "İzlenen uygulamalar"
  bağlantısından hemen sonra "Uygulama ekle" bağlantısı vardır ve "Uygulama ekle" ekranını açar.
  - Ekranın başlığı "Uygulama ekle"dir; ekranda ServiceName ve sağlık adresi alanları (görünür etiket ve
    0005'teki ipucu metinleriyle) ve "Uygulama ekle" düğmesi vardır.
  - Oturumsuz kullanıcı menüyü ve ekranı göremez; ekranın adresine gidince giriş ekranına yönlenir.
  - Ekran açılırken veri yüklemez; yükleniyor, boş ya da hata hâli yoktur. Formun durumları: boş form,
    kaydediliyor, başarılı, alan hatası, genel hata (self-critique E-5).
- [ ] CB-2 — **Başarılı ekleme:** Kurallara uyan bir ServiceName ve sağlık adresiyle "Uygulama ekle"
  seçilince uygulama izlemeye alınır.
  - Kaydedilirken düğme "Kaydediliyor…" yazar ve ikinci kez seçilemez.
  - Ardından kullanıcı aynı ekranda kalır; "<ServiceName> izlemeye alındı." mesajı ve "İzlenen
    uygulamalar" ekranına giden bir bağlantı görünür; iki alan boşalır. Önceki eklemenin mesajı yeni
    sonuç gelince kalkar (E-4).
  - Eklenen uygulama "İzlenen uygulamalar" ekranında Bilinmiyor durumuyla Ayakta bölümünde görünür;
    0012'deki gibi ekleyen yazmaz. İlk denetimden sonra durumu güncellenir. Arka arkaya birden çok
    uygulama eklenebilir.
- [ ] CB-3 — **Reddedilen ekleme:** Aşağıdakilerin her birinde uygulama eklenmez, başarı mesajı çıkmaz:
  - Geçersiz ServiceName ve 0005 AC-3'teki kural dışı adresler: ilgili alanın yanında mesaj.
  - Zaten izlenen bir ServiceName: ServiceName alanının yanında mesaj (0005 AC-2).
  - 200 izlenen uygulama varken: eklenemeyişin nedeni ekranda yazar (0005 AC-11).
  - Ekleme o an yapılamıyorsa (sistem yanıt vermiyor): "İşlem şu anda yapılamıyor. Lütfen biraz sonra
    yeniden deneyin." mesajı.

  Her durumda girilen ServiceName ve sağlık adresi alanlarda kalır; kullanıcı yalnızca hatalı olanı
  düzeltir (E-2). Önceki eklemenin başarı mesajı kalkar (E-4).
- [ ] CB-4 — **Klavye ve ekran okuyucu:** Menüdeki bağlantıdan eklemenin sonuna kadar her şey yalnızca
  klavyeyle yapılır. Alan hataları alanlara bağlıdır; hata ve başarı mesajları ekran okuyucuya
  duyurulur. Başarılı eklemeden sonra odak ServiceName alanına, reddedilen eklemeden sonra ilk hatalı
  alana gider (E-3). Ekranda açık ve koyu temada WCAG 2.1 AA ihlali yoktur. Ekran 320 px genişlikte yatay
  taşmaz (üst menünün kendi taşması hariç; Out of scope).

## Preserved behavior
- [ ] PB-1 — **"İzlenen uygulamalar" ekranı:** 0014'teki hâliyle kalır: ekranın içeriğinde ekleme formu,
  düğmesi ya da bağlantısı yoktur (0014 CB-1), yerleşim, boş durum, klavye sırası ve erişilebilirlik
  0014 CB-2…CB-4'teki gibidir. Düzenleme, izlemeden çıkarma, durum grafiği ve Ayakta/Down bölümleri
  0012 ve 0013'teki gibi çalışır.
- [ ] PB-2 — **Kurallar:** ServiceName tekliği, adres kuralları, 200 sınırı, AIHub'ın kendi kaydı ve
  izlemeden çıkarılıp yeniden eklenen uygulamanın Bilinmiyor durumundan başlaması 0005'teki gibidir.
  Bu kuralların sistem düzeyindeki davranışı değişmez.
- [ ] PB-3 — **Yetki:** Oturum kanıtı olmadan uygulama eklenemez, değiştirilemez, çıkarılamaz (0005
  AC-1). Rol ayrımı yoktur; giriş yapmış her kullanıcı ekleyebilir.
- [ ] PB-4 — **Panelin geri kalanı:** Üst menünün diğer bağlantıları (Dashboard, Loglar, Kullanıcılar,
  İzlenen uygulamalar, Şifre değiştir, Çıkış yap), Down uyarısı (yeni ekran dahil her ekranda), oturum
  düşmesi ve diğer ekranlar bugünkü gibi çalışır.

## Out of scope
- Rol ya da yetki mekanizması (yalnızca bazı kullanıcıların ekleyebilmesi): sonra ayrı bir iş (S-2).
- "İzlenen uygulamalar" ekranından yeni ekrana bağlantı, ya da o ekranın düzeninde herhangi bir değişiklik
  (S-6).
- Servislerin kendilerini API anahtarıyla kaydetmesi; toplu ekleme; formda yeni alan.
- Ekleme kurallarının (ServiceName tekliği, adres kuralları, 200 sınırı) değişmesi.
- "Düzenle" ve "İzlemeden çıkar" işlemlerinin bu ekrana taşınması.
- Panelin üst menüsünün 320 px'te yatay taşması (G-4, ayrı CHANGE); yeni bağlantı bu taşmayı biraz
  artırır, bu bilerek kabul edilir.
- Dashboard'da değişiklik; üst menüde etkin sayfa göstergesi (E-6).
- **Testler (self-critique E-7):** Mevcut testler yalnızca yukarıdaki Supersedes satırlarıyla eşleşerek
  yeniden yazılabilir; her biri planda ilgili satırla eşleştirilir. Hiçbir test gevşetilmez.
- Split: gerekmedi (tek yetenek, 4 CB + 4 PB; self-critique E-8).

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots)
- [ ] Spec moved to `specs/done/` (immutable there)
