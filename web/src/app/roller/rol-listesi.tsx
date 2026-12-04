"use client";

import { useRef, useState } from "react";
import { ModalPencere, PencereBasligi } from "@/components/modal-pencere";
import type { PermissionInfo, RoleRow } from "@/lib/api-client";
import { ROL_ADI_ALANI, RolFormu } from "./rol-penceresi";
import { SilmeOnayi } from "./silme-onayi";

const ikincil = "rounded border border-zinc-300 px-3 py-1 text-sm hover:bg-zinc-100 dark:border-zinc-700 dark:hover:bg-zinc-800";
const BASLIK = "rol-pencere-baslik";
const ARTI = "rol-ekle";

/** Penceredeki görünüm. `no`: görünümün ait olduğu açılış (form her açılışta yeniden kurulur). */
type Gorunum = { no: number } & ({ tur: "ekle" } | { tur: "duzenle"; rol: RoleRow } | { tur: "sil"; rol: RoleRow });
type YeniGorunum = { tur: "ekle" } | { tur: "duzenle"; rol: RoleRow } | { tur: "sil"; rol: RoleRow };

const basliklar: Record<Gorunum["tur"], string> = { ekle: "Rol ekle", duzenle: "Rolü düzenle", sil: "Rolü sil" };
const ilkOdak: Record<Gorunum["tur"], string> = { ekle: `#${ROL_ADI_ALANI}`, duzenle: `#${ROL_ADI_ALANI}`, sil: "#sil-vazgec" };

/** Satırdaki yetki özeti (States): Süper Admin "Bütün yetkiler", hiç yetkisi olmayan rol "Yetki yok". */
function yetkiOzeti(rol: RoleRow, yetkiler: PermissionInfo[]) {
  if (rol.isSuperAdmin) return "Bütün yetkiler";
  const adlar = yetkiler.filter((y) => rol.effectivePermissions.includes(y.code)).map((y) => y.name);
  return adlar.length === 0 ? "Yetki yok" : adlar.join(", ");
}

/**
 * "Roller" ekranının gövdesi (Spec 0023, User experience 2–4, AC-10, AC-11): başlık satırı (+ düğmesi), liste ve tek
 * modal pencere (ekle, düzenle ya da sil onayı). Sıralama backend'dedir (R-4). Sabit rollerde düğme yoktur, "Sabit rol"
 * etiketi görünür. Pencere kapanınca odak açan düğmeye, o yoksa (rol silindiyse) + düğmesine döner (Accessibility).
 */
export function RolListesi({ roller, yetkiler }: { roller: RoleRow[]; yetkiler: PermissionInfo[] }) {
  const pencereRef = useRef<HTMLDialogElement>(null);
  const artiRef = useRef<HTMLButtonElement>(null);
  const [gorunum, setGorunum] = useState<Gorunum | null>(null);
  const [isleniyor, setIsleniyor] = useState(false);
  const acan = useRef<string | null>(null);
  const sonAcilis = useRef(0);

  function ac(yeni: YeniGorunum, dugme: string) {
    acan.current = dugme;
    sonAcilis.current += 1;
    setGorunum({ ...yeni, no: sonAcilis.current });
  }

  /**
   * Silme başarılı: satır liste yenilenince kalkar, ama pencere yenilemeden önce kapanabilir. Odak bir an duran "Sil"
   * düğmesine dönüp satırla kaybolmasın diye doğrudan + düğmesine gider (Accessibility; review 1 sonrası tam kontrol).
   */
  function silindi() {
    acan.current = ARTI;
    kapat();
  }

  function kapat() {
    pencereRef.current?.close();
  }

  function kapandi() {
    setGorunum(null);
    setIsleniyor(false);
    const hedef = acan.current;
    acan.current = null;
    ((hedef ? document.getElementById(hedef) : null) ?? artiRef.current)?.focus();
  }

  const ozelRolYok = roller.every((r) => r.isFixed);

  return (
    <>
      {/* Başlık satırı: başlık ve + düğmesi (0016/0017 düzeni). */}
      <div className="mb-4 flex flex-wrap items-center justify-between gap-x-3">
        <h1 className="text-xl font-semibold">Roller</h1>
        <button
          ref={artiRef}
          id={ARTI}
          type="button"
          onClick={() => ac({ tur: "ekle" }, ARTI)}
          aria-label="Rol ekle"
          title="Rol ekle"
          className="inline-flex h-10 w-10 shrink-0 items-center justify-center rounded border border-zinc-300 hover:bg-zinc-100 dark:border-zinc-700 dark:hover:bg-zinc-800"
        >
          <svg aria-hidden="true" viewBox="0 0 24 24" className="h-5 w-5" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round">
            <path d="M12 5v14M5 12h14" />
          </svg>
        </button>
      </div>

      <div className="overflow-x-auto">
        <table className="w-full border-collapse text-left text-sm">
          <caption className="sr-only">Roller</caption>
          <thead className="border-b border-zinc-300 dark:border-zinc-700">
            <tr>
              <th scope="col" className="px-3 py-2 font-semibold">Rol</th>
              <th scope="col" className="px-3 py-2 font-semibold">Yetkiler</th>
              <th scope="col" className="px-3 py-2 font-semibold">Kullanıcı</th>
              <th scope="col" className="px-3 py-2 font-semibold"><span className="sr-only">İşlem</span></th>
            </tr>
          </thead>
          <tbody>
            {roller.map((rol) => (
              <tr key={rol.id} className="border-b border-zinc-200 align-top dark:border-zinc-800">
                <td className="px-3 py-2">
                  <span className="break-words">{rol.name}</span>{" "}
                  {rol.isFixed && (
                    <span className="ml-2 inline-block rounded bg-zinc-200 px-2 py-0.5 text-xs font-medium text-zinc-800 dark:bg-zinc-800 dark:text-zinc-200">
                      Sabit rol
                    </span>
                  )}
                </td>
                <td className="px-3 py-2">{yetkiOzeti(rol, yetkiler)}</td>
                <td className="px-3 py-2">{rol.userCount}</td>
                <td className="px-3 py-2">
                  {!rol.isFixed && (
                    <div className="flex flex-wrap gap-2">
                      <button id={`${rol.id}-duzenle`} type="button" onClick={() => ac({ tur: "duzenle", rol }, `${rol.id}-duzenle`)} aria-label={`${rol.name}: Düzenle`} className={ikincil}>
                        Düzenle
                      </button>
                      <button id={`${rol.id}-sil`} type="button" onClick={() => ac({ tur: "sil", rol }, `${rol.id}-sil`)} aria-label={`${rol.name}: Sil`} className={ikincil}>
                        Sil
                      </button>
                    </div>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {ozelRolYok && (
        <p role="status" className="mt-4 rounded border border-dashed border-zinc-300 p-6 text-center font-medium dark:border-zinc-700">
          Henüz özel rol yok
        </p>
      )}

      <ModalPencere pencereRef={pencereRef} acik={gorunum !== null} baslikId={BASLIK} ilkOdak={gorunum ? ilkOdak[gorunum.tur] : ""} kilitli={isleniyor} onKapandi={kapandi}>
        {gorunum && (
          <div key={gorunum.no}>
            <PencereBasligi id={BASLIK} baslik={basliklar[gorunum.tur]} onKapat={kapat} kapatKilitli={isleniyor} />
            {gorunum.tur === "ekle" && <RolFormu yetkiler={yetkiler} onBitti={kapat} onVazgec={kapat} onIsleniyor={setIsleniyor} />}
            {gorunum.tur === "duzenle" && <RolFormu rol={gorunum.rol} yetkiler={yetkiler} onBitti={kapat} onVazgec={kapat} onIsleniyor={setIsleniyor} />}
            {gorunum.tur === "sil" && <SilmeOnayi rol={gorunum.rol} onBitti={silindi} onVazgec={kapat} onIsleniyor={setIsleniyor} />}
          </div>
        )}
      </ModalPencere>
    </>
  );
}
