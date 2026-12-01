# Spec 0016 — İzlenen uygulamalar: + simgesiyle açılan ekleme penceresi (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0016-plan.md`
- Source: sohbet isteği "uygulama ekleme sayfasını menuden kaldır izlenen uygulamalar sayfasında sağ üst köşeye artı iconu koy bir popup açarak health olarak izlenecek uygulama için açılan popup da kaydet" (harun.ozdek, 2026-11-30); triage: CHANGE (eklemenin yeri 0015'teki ayrı ekrandan "İzlenen uygulamalar" ekranındaki pencereye taşınır; kurallar aynı kalır).
- Design: yok. Tasarım bağlantısı verilmedi; mevcut panel stili kullanılır, görsel uydurulmaz. Doğrulama önce/sonra ekran görüntüleriyle yapılır (S-7).
- Supersedes:
  - 0015 CB-1: üst menüdeki "Uygulama ekle" bağlantısı ve "Uygulama ekle" ekranı (`/uygulama-ekle`). İkisi de kalkar (S-1).
  - 0015 CB-2: "Ardından kullanıcı aynı ekranda kalır; … 'İzlenen uygulamalar' ekranına giden bir bağlantı görünür; iki alan boşalır." Başarılı kayıttan sonra pencere kapanır (S-4).
  - 0015 Supersedes satırı ve S-6: "Panelde tek ekleme yolu 'Uygulama ekle' ekranındaki formdur" ve "'İzlenen uygulamalar' ekranı yeni yere bağlantı vermez". Panelde tek ekleme yolu artık "İzlenen uygulamalar" ekranındaki + simgesiyle açılan penceredir.
  - 0015 PB-1: "ekranın içeriğinde ekleme formu, düğmesi ya da bağlantısı yoktur (0014 CB-1)" ifadesi.
  - 0014 CB-1: "Bu ekranda uygulama eklemenin bir yolu (düğme, bağlantı, klavye kısayolu) yoktur." Ekranda + düğmesi ve onun açtığı pencere vardır. Ekranın kendisinde (pencere dışında) hâlâ ekleme formu ya da alanı yoktur.
  - 0014 CB-3: "Bir forma, düğmeye … yönlendiren açıklama metni yoktur" ifadesi yalnızca + düğmesinin varlığı bakımından; boş durum metni aynen kalır, + düğmesi başlık satırındadır.
  - 0014 CB-4: "Tab sırasında … ulaşılan ilk öğe bir uygulama satırının 'Düzenle' düğmesidir" ve "Ekran okuyucu 'Uygulama ekle' adlı bir … düğme bulmaz." Ana içerikteki ilk odak durağı + düğmesidir (adı "Uygulama ekle"), ardından satırlar gelir.
- Clarify kararları (harun.ozdek, 2026-11-30), S-1…S-7 önerilerle kabul edildi:
  - **S-1:** "Uygulama ekle" menü bağlantısı ve ekranı kalkar; `/uygulama-ekle` adresi panelin olağan "bulunamadı" sayfasını gösterir.
  - **S-2:** Sayfa başlığıyla aynı satırda, sağ uçta bir + düğmesi; görünür metni yok, erişilebilir adı ve ipucu "Uygulama ekle"; dokunma hedefi en az 40 px.
  - **S-3:** Modal pencere, başlığı "Uygulama ekle"; açıkken arka plan kullanılamaz, odak ServiceName alanına gider ve pencerede kalır; Esc, "Vazgeç" ve × ile kapanır, odak + düğmesine döner; pencere dışına tıklamak kapatmaz.
  - **S-4:** Başarılı kayıtta pencere kapanır, uygulama listede hemen Bilinmiyor durumuyla görünür, "<ServiceName> izlemeye alındı." mesajı ekranda görünür ve duyurulur, odak + düğmesine döner.
  - **S-5:** Reddedilen kayıt 0015'teki gibidir (alan yanında hata, aynı ServiceName, 200 sınırı, genel hata); pencere açık kalır, değerler korunur, odak ilk hatalı alana gider. Vazgeçilerek kapatılan pencerede girilenler atılır.
  - **S-6:** + düğmesi liste dolu, boş ya da "Durum güncellenemedi" notuyla gösterilirken görünür; ekran yüklenirken ve "yeniden dene" hatasında görünmez.
  - **S-7:** Tasarım bağlantısı yok.
- Self-critique kararları (harun.ozdek, 2026-11-30), önerilerle kabul edildi: **E-1** başarı mesajı başlık satırında, + düğmesinin solunda; pencere yeniden açılınca kalkar, süreyle kaybolmaz (CB-4); **E-2** "başlık satırı" başlık, + düğmesi ve başarı mesajından oluşur, 0014 CB-2'deki sıra bu satırla devam eder (CB-2); **E-3** pencere açıkken ekran güncellenir ya da Down uyarısı belirirse pencere, girilen değerler ve odak kaybolmaz (CB-3); **E-4** kayıt sırasında oturum düşerse mevcut davranış: giriş ekranına yönlenir (PB-3); **E-5** başarıdan sonra odak + düğmesine döner, mesaj ayrıca duyurulur (CB-5); **E-6** test değişikliği yalnızca Supersedes satırlarıyla eşleşerek (Out of scope); **E-7** split gerekmez.
- Spec onayı: harun.ozdek, 2026-11-30.
- Spec değişikliği (review 1 triage F-1; onay: harun.ozdek, 2026-11-30): CB-3'e "kayıt sürerken pencere kapatılamaz; yine de kapanırsa başarı mesajı görünür" eklendi.
- Spec değişikliği (review 1 triage F-2 ve review 2 triage N-2; onay: harun.ozdek, 2026-11-30): E-1 ve CB-4'e dar ekran istisnası (md altında mesaj başlık satırının içinde alt satırda) ve "eski gönderimin sonucu yeniden açılan pencereyi kapatmaz" eklendi.

## Intent
Operasyon ekibi uygulama eklemeyi, izlediği listenin bulunduğu ekrandan yapmak istiyor; ayrı bir menü
adımı gereksiz bulunuyor. Bu değişiklikle üst menüdeki "Uygulama ekle" bağlantısı ve ekranı kalkar;
"İzlenen uygulamalar" ekranının sağ üst köşesindeki + düğmesi, ServiceName ve sağlık adresinin girildiği
bir pencere açar ve kayıt orada yapılır. Kurallar, düzenleme, izlemeden çıkarma ve ekranın geri kalanı
değişmez; rol ayrımı yapılmaz.

## Changed behavior
- [ ] CB-1 — **Menü ve eski ekran kalkar:** Üst menüde "Uygulama ekle" bağlantısı yoktur. `/uygulama-ekle`
  adresine gidilince panelin "bulunamadı" sayfası görünür; panelde başka bir ekranda ekleme formu yoktur.
- [ ] CB-2 — **+ düğmesi:** "İzlenen uygulamalar" ekranında sayfa başlığıyla aynı satırda, sağ uçta bir
  + düğmesi vardır. Görünür metni yoktur; erişilebilir adı ve fareyle üzerine gelince çıkan ipucu
  "Uygulama ekle"dir; en az 40 × 40 px'tir. Düğme liste dolu, boş ve "Durum güncellenemedi" notuyla
  gösterilirken görünür; yükleniyor ve "yeniden dene" hata hâllerinde görünmez. Ekranda pencere dışında
  ekleme formu ya da giriş alanı yoktur. "Başlık satırı" sayfa başlığı, + düğmesi ve (varsa) başarı
  mesajından oluşur; yerleşim 0014 CB-2'deki sırayla kalır (başlık satırı, "Durum dağılımı", Ayakta ve
  Down bölümleri), başlık satırı ile "Durum dağılımı" arasında başka öğe yoktur ve 320 px'te taşmaz (E-2).
- [ ] CB-3 — **Pencere:** + düğmesi "Uygulama ekle" başlıklı modal bir pencere açar: ServiceName ve sağlık
  adresi alanları (görünür etiket ve 0005'teki ipuçlarıyla), "Kaydet" ve "Vazgeç" düğmeleri ve bir ×
  (kapat) düğmesi. Pencere açıkken arka plandaki ekran kullanılamaz ve ekran okuyucuya kapalıdır. Esc,
  "Vazgeç" ya da × pencereyi kapatır; pencere dışına tıklamak kapatmaz. Kapanınca girilen değerler
  atılır; yeniden açılınca alanlar boştur. Kapanınca odak + düğmesine döner. Pencere açıkken liste
  güncellenir ya da Down uyarısı belirirse pencere açık kalır; girilen değerler ve odak kaybolmaz (E-3).
  Kayıt sürerken ("Kaydediliyor…") "Vazgeç" ve × devre dışıdır, Esc pencereyi kapatmaz; pencere yine de
  kapanırsa (tarayıcı sınırı) ve kayıt başarılı olursa başarı mesajı başlık satırında görünür (review 1 F-1).
- [ ] CB-4 — **Kayıt:** Kurallara uyan değerlerle "Kaydet" seçilince uygulama izlemeye alınır.
  - Kaydedilirken düğme "Kaydediliyor…" yazar ve ikinci kez seçilemez.
  - Ardından pencere kapanır; uygulama listede sayfa yenilenmeden Bilinmiyor durumuyla Ayakta
    bölümünde görünür (0012'deki gibi ekleyen yazmaz); başlık satırında, + düğmesinin solunda
    "<ServiceName> izlemeye alındı." mesajı görünür. Mesaj süreyle kaybolmaz; pencere yeniden açılınca
    kalkar (E-1). Dar ekranda (md altı) mesaj başlık satırının içinde, başlık ile + düğmesinin altındaki
    satırdadır; geniş ekranda + düğmesinin solundadır (review 1 F-2). Bir gönderimin sonucu, pencere o sırada
    yeniden açılmışsa yeni pencereyi kapatmaz ve mesaj açık pencerenin arkasında gösterilmez (review 2 N-2).
  - Reddedilen kayıtta (geçersiz ServiceName ve 0005 AC-3'teki kural dışı adresler alan yanında; zaten
    izlenen ServiceName ServiceName alanının yanında; 200 sınırında 0005 AC-11'deki neden; sistem yanıt
    vermezken "İşlem şu anda yapılamıyor. Lütfen biraz sonra yeniden deneyin.") pencere açık kalır,
    girilen değerler alanlarda kalır, uygulama eklenmez.
- [ ] CB-5 — **Klavye ve ekran okuyucu:** + düğmesine Tab ile ulaşılır; ana içerikteki ilk odak durağıdır.
  Ekleme yalnızca klavyeyle tamamlanır. Pencere açılınca odak ServiceName alanına gider ve Tab pencerenin
  dışına çıkmaz. Alan hataları alanlara bağlıdır; hata mesajları ve başarı mesajı ekran okuyucuya
  duyurulur; reddedilen kayıtta odak ilk hatalı alana, alan hatası yoksa ServiceName alanına gider.
  Başarılı kayıttan sonra odak + düğmesine döner (E-5).
  Pencere açık ve kapalıyken, açık ve koyu temada WCAG 2.1 AA ihlali yoktur. Pencere 320 px genişlikte
  taşmaz.

## Preserved behavior
- [ ] PB-1 — **İzleme ekranı:** Durum simgeleri, "Durum dağılımı" grafiği, Ayakta ve Down bölümleri
  (sıralama, başlık sayıları, kartlar), satırdaki "Düzenle" ve onaylı "İzlemeden çıkar", 10 saniyede bir
  güncelleme ve "Durum güncellenemedi" notu 0012, 0013 ve 0014'teki gibi çalışır. Boş durum metni
  "Henüz izlenen uygulama yok"tur.
- [ ] PB-2 — **Kurallar:** ServiceName tekliği, adres kuralları, 200 sınırı, AIHub'ın kendi kaydı ve
  yeniden eklenen uygulamanın Bilinmiyor'dan başlaması 0005'teki gibidir; sistem düzeyindeki davranış
  değişmez.
- [ ] PB-3 — **Yetki:** Oturum kanıtı olmadan uygulama eklenemez, değiştirilemez, çıkarılamaz (0005 AC-1);
  oturumsuz kullanıcı "İzlenen uygulamalar" ekranını göremez. Kayıt sırasında oturum düşmüşse kullanıcı
  bugünkü gibi giriş ekranına yönlenir (E-4). Rol ayrımı yoktur.
- [ ] PB-4 — **Panelin geri kalanı:** Üst menünün kalan bağlantıları (Dashboard, Loglar, Kullanıcılar,
  İzlenen uygulamalar, Şifre değiştir, Çıkış yap), Down uyarısı, dashboard ve diğer ekranlar bugünkü gibi
  çalışır.

## Out of scope
- Rol ya da yetki mekanizması (sonra ayrı bir iş).
- `/uygulama-ekle` adresinin "İzlenen uygulamalar" ekranına yönlendirilmesi (S-1: adres kalkar).
- Düzenleme ve izlemeden çıkarmanın pencereye taşınması; pencerede yeni alan; toplu ekleme.
- Ekleme kurallarının değişmesi; backend'de değişiklik.
- Panelin üst menüsünün 320 px'te yatay taşması (G-4, ayrı CHANGE).
- Dashboard'da değişiklik.
- **Testler (self-critique E-6):** Mevcut testler yalnızca yukarıdaki Supersedes satırlarıyla eşleşerek
  yeniden yazılabilir; her biri planda ilgili satırla eşleştirilir (0015'in `uygulama-ekle.spec.ts`
  testleri pencere testlerine dönüşür). Hiçbir test gevşetilmez.
- Split: gerekmedi (tek yeteneğin yeri değişir; 5 CB + 4 PB; self-critique E-7).

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots)
- [ ] Spec moved to `specs/done/` (immutable there)
