import type { Metadata } from "next";
import { getMeQuiet, listRoles, listUsers, type RoleRow } from "@/lib/api-client";
import { getSession } from "@/lib/auth/session";
import { LocalTime } from "@/lib/format-time";
import { AktiflikDugmesi } from "./aktiflik-dugmesi";
import { KullaniciEkleFormu } from "./kullanici-ekle-formu";
import { RolDegistir } from "./rol-degistir-penceresi";

export const metadata: Metadata = { title: "AIHub — Kullanıcılar" };

/**
 * Kullanıcılar ekranı (Spec 0004, R-7, R-8, R-11, AC-11): liste, ekleme ve pasifleştir/etkinleştir.
 * Pasif kullanıcının durum hücresi pasifleştireni ve zamanını da gösterir.
 * Kullanıcı kendi satırında pasifleştirme görmez; kural ayrıca backend'de uygulanır.
 * Spec 0023, R-7: Rol sütunu herkese; rol seçimi ve "Rolü değiştir" yalnızca Süper Admin'e (rol listesini yalnızca o okur).
 */
export default async function KullanicilarPage() {
  const [result, session, me] = await Promise.all([listUsers("/kullanicilar"), getSession(), getMeQuiet()]);
  if (!result.ok) {
    // Hata sınırı "yeniden dene" gösterir (error.tsx).
    throw new Error("Kullanıcılar okunamadı.");
  }

  if (!me) {
    // Review 1 F-5: rol okunamazsa form Süper Admin'e rol alanı olmadan ve yanlış "Yetkisiz" notuyla çizilir; yeniden dene.
    throw new Error("Kullanıcının kendi bilgisi okunamadı.");
  }

  let roller: RoleRow[] | null = null;
  if (me.role.isSuperAdmin) {
    const rolSonucu = await listRoles("/kullanicilar");
    if (!rolSonucu.ok) {
      throw new Error("Roller okunamadı.");
    }
    roller = rolSonucu.data.roles;
  }

  return (
    <>
      <h1 className="mb-4 text-xl font-semibold">Kullanıcılar</h1>
      <KullaniciEkleFormu roller={roller} />
      <div className="overflow-x-auto">
        <table className="w-full border-collapse text-left text-sm">
          <caption className="sr-only">Panel kullanıcıları</caption>
          <thead className="border-b border-zinc-300 dark:border-zinc-700">
            <tr>
              <th scope="col" className="px-3 py-2 font-semibold">Kullanıcı adı</th>
              <th scope="col" className="px-3 py-2 font-semibold">Görünen ad</th>
              <th scope="col" className="px-3 py-2 font-semibold">Durum</th>
              <th scope="col" className="px-3 py-2 font-semibold">Son giriş</th>
              <th scope="col" className="px-3 py-2 font-semibold">Ekleyen</th>
              <th scope="col" className="px-3 py-2 font-semibold">Eklenme</th>
              <th scope="col" className="px-3 py-2 font-semibold">Rol</th>
              <th scope="col" className="px-3 py-2 font-semibold"><span className="sr-only">İşlem</span></th>
            </tr>
          </thead>
          <tbody>
            {result.data.map((user) => (
              <tr key={user.id} className="border-b border-zinc-200 dark:border-zinc-800">
                <td className="px-3 py-2 font-mono">{user.userName}</td>
                <td className="px-3 py-2">{user.displayName}</td>
                <td className="px-3 py-2">
                  {user.isActive ? (
                    "Aktif"
                  ) : (
                    <>
                      Pasif
                      {/* R-11: kim tarafından ve ne zaman pasifleştirildiği. */}
                      {user.deactivatedAt && (
                        <span className="block text-xs text-zinc-600 dark:text-zinc-400">
                          {user.deactivatedBy ?? "—"}, <LocalTime iso={user.deactivatedAt} />
                        </span>
                      )}
                    </>
                  )}
                </td>
                <td className="px-3 py-2">{user.lastLoginAt ? <LocalTime iso={user.lastLoginAt} /> : "—"}</td>
                <td className="px-3 py-2">{user.createdBy ?? "Kurulum"}</td>
                <td className="px-3 py-2"><LocalTime iso={user.createdAt} /></td>
                <td className="px-3 py-2">{user.roleName}</td>
                <td className="px-3 py-2">
                  {user.id === session.userId ? (
                    <span className="text-xs text-zinc-600 dark:text-zinc-400">Siz</span>
                  ) : (
                    <div className="flex flex-wrap items-start gap-2">
                      {/* Aktiflik değişince bileşen yeniden kurulur: onay adımı kendiliğinden kapanır. */}
                      <AktiflikDugmesi key={`${user.id}-${user.isActive}`} id={user.id} userName={user.userName} active={user.isActive} />
                      {/* Pencerenin formu her açılışta güncel rolle yeniden kurulur. */}
                      {roller && <RolDegistir kullanici={user} roller={roller} />}
                    </div>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}
