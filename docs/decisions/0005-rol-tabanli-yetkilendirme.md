# ADR 0005 — Panelde rol tabanlı yetkilendirme

- Status: Accepted
- Date: 2026-12-04
- Revised: 2026-12-04 — 0022 review 1: eşleme testinin türü düzeltildi (N-3); Consequences'a 0023 için yetki yükseltme riski notu eklendi (F-2). Karar değişmedi.

## Context
Spec 0002 ve 0004'ten beri panele giriş yapan her kullanıcı her ekranı görür ve her işlemi yapar ("herkes her şeyi
görür"). Yöneticiler bunu değiştirmek istiyor: en üstte sabit bir Süper Admin olacak. Süper Admin panelden roller
tanımlayacak ve kullanıcıların yalnızca rollerinin izin verdiği ekranları görüp işlemleri yapmasını sağlayacak
(Spec 0022, 0023, 0024).

Kısıtlar:
- Oturum, AIHub'ın kendi imzaladığı token'dır (ADR 0002). Her istekte kullanıcının aktifliği ve güvenlik damgası
  depodan okunur; pasifleştirme ve şifre değişikliği bu yüzden bir sonraki istekte etkilidir.
- Panel BFF desenindedir; backend panelden bağımsız olarak doğrudan çağrılabilir. Gizlemek koruma değildir.

## Decision
Yetkiler kodda tanımlı sabit bir listedir: ekran başına Görüntüle ve Yönet. Roller veritabanında tutulur ve bu
listeden yetki seçer. Her kullanıcının tek rolü vardır. Sabit bir Süper Admin rolü bütün yetkilere sahiptir ve rolleri
yalnızca o yönetir.

Backend her panel endpoint'ini açıkça bir yetkiye ya da "yalnızca giriş"e bağlar. Yetki, her istekte oturum
doğrulamasıyla aynı sorguda depodan okunur; token'a yetki yazılmaz. Böylece rol değişikliği bir sonraki istekte
etkilidir. Bağlanmamış bir endpoint'i bir entegrasyon testi (`YetkiEslemeTestleri`) yakalar.

## Consequences
- **Kazanılanlar:**
  - Erişim rolle daraltılabilir.
  - Koruma backend'dedir: panel yalnızca gösterir ya da gizler (Spec 0024).
  - Değişiklik oturumu bitirmeden etkili olur.
  - Yeni endpoint korumasız kalamaz.
- **Bedeller:**
  - Her panel isteğinde kullanıcı satırıyla birlikte rolü de okunur (mevcut sorguya bir birleştirme).
  - Yetki listesi kodla birlikte değişir; yeni bir ekran yeni yetki ve geçiş gerektirir.
  - Süper Admin'i kaybetmemek için kurallar gerekir (son aktif Süper Admin korunur).
  - **Yetki yükseltme riski (0022 review 1, F-2):** Kullanıcılar: Yönet yetkisi olan biri yeni kullanıcı oluşturabilir
    ve 0022'de yeni kullanıcı "Tam yetki" alır. Özel roller 0023'te gelince, yalnızca kullanıcı yönetimi yetkisi olan
    dar bir rol kendine tam yetkili bir hesap açabilir. 0023 bunu kısıt olarak ele almalıdır: yeni kullanıcının
    varsayılan rolü yetkisiz olmalı ya da rolü yalnızca Süper Admin seçebilmelidir.
- Spec 0002 ve 0004'teki "herkes her şeyi görür" kararı bu ADR ile değişir. O spec'ler `specs/done/`'da değişmeden
  kalır; `docs/domain.md` güncellenir.

## Alternatives considered
- **Yetkileri token'a yazmak:** İstek başına depo okuması gerekmez. Ama rol değişikliği oturum yenilenene kadar
  etkisiz kalır (C-6 ile çelişir) ve token büyür. İstek başına okuma bugün zaten yapılıyor (aktiflik ve damga).
- **Yetkilerin de panelden tanımlanması:** Kod denetlemediği bir yetkiyi koruyamaz; yalnızca etiket olurdu
  (0022 clarify C-1).
- **Endpoint'lerin panelde tek tek seçilmesi:** Çok esnek ama ~25 teknik satır olur ve tutarsız seçimler mümkün
  hale gelir (silebilir ama listeleyemez). Ekran başına Görüntüle/Yönet seçildi (0022 clarify).
- **Birden çok rol:** Esnek ama kimin neye yetkili olduğunu anlamak zorlaşır. Tek rol seçildi.

## Revisit triggers
- Veri düzeyinde kısıtlama ihtiyacı (ör. yalnızca belirli uygulamaların logları).
- Harici bir kimlik sağlayıcısına geçiş (rol eşleme).
- İstek başına rol okumasının ölçülebilir bir gecikme yaratması.
