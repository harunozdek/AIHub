"use client";

import { useActionState, useEffect, useEffectEvent, useRef } from "react";
import type { PermissionInfo, RoleRow } from "@/lib/api-client";
import { rolKaydetAction, type RolKayitState } from "./actions";
import { YetkiSecimi } from "./yetki-secimi";

const inputClass = "mt-1 w-full rounded border border-zinc-400 bg-white px-2 py-1.5 dark:border-zinc-600 dark:bg-zinc-900";
const ikincil = "rounded border border-zinc-300 px-4 py-2 text-sm hover:bg-zinc-100 dark:border-zinc-700 dark:hover:bg-zinc-800";
export const ROL_ADI_ALANI = "rol-name";

/**
 * "Rol ekle" / "Rolü düzenle" penceresinin formu (Spec 0023, R-2, AC-11). Düzenlemede mevcut ad ve seçim gelir.
 * Reddedilen kayıtta değerler kalır, odak ad alanına gider, alan hataları alanlara bağlanıp duyurulur. Kayıt sürerken
 * düğmeler devre dışıdır ve durum üst bileşene bildirilir (× ve Esc için).
 */
export function RolFormu({
  rol,
  yetkiler,
  onBitti,
  onVazgec,
  onIsleniyor,
}: {
  rol?: RoleRow;
  yetkiler: PermissionInfo[];
  onBitti: () => void;
  onVazgec: () => void;
  onIsleniyor: (isleniyor: boolean) => void;
}) {
  const [state, action, pending] = useActionState<RolKayitState, FormData>(async (onceki, form) => {
    const sonuc = await rolKaydetAction(onceki, form);
    if (sonuc.done) onBitti();
    return sonuc;
  }, { deneme: 0 });
  const alanRef = useRef<HTMLInputElement>(null);
  const durumBildir = useEffectEvent(onIsleniyor);

  useEffect(() => {
    durumBildir(pending);
  }, [pending]);

  useEffect(() => {
    if (state.deneme > 0 && !state.done) alanRef.current?.focus();
  }, [state]);

  const adHatasi = state.errors?.name?.[0];
  const yetkiHatasi = state.errors?.permissions?.[0];
  const ad = state.value?.name ?? rol?.name ?? "";
  const secili = state.value?.permissions ?? rol?.permissions ?? [];

  return (
    <form action={action} aria-label={rol ? "Rolü düzenle" : "Rol ekle"} className="grid gap-4">
      {rol && <input type="hidden" name="id" value={rol.id} />}
      <div className="min-w-0">
        <label htmlFor={ROL_ADI_ALANI} className="block text-sm font-medium">Rol adı</label>
        <input
          ref={alanRef}
          key={`name-${state.deneme}`}
          id={ROL_ADI_ALANI}
          name="name"
          type="text"
          autoComplete="off"
          required
          defaultValue={ad}
          aria-invalid={adHatasi ? true : undefined}
          aria-describedby={adHatasi ? `${ROL_ADI_ALANI}-hata` : undefined}
          className={inputClass}
        />
        {adHatasi && <p id={`${ROL_ADI_ALANI}-hata`} className="mt-1 text-sm text-red-700 dark:text-red-300">{adHatasi}</p>}
      </div>
      <YetkiSecimi key={`yetki-${state.deneme}`} yetkiler={yetkiler} secili={secili} hata={yetkiHatasi} />
      <div aria-live="polite">
        {state.message && <p key={state.deneme} role="alert" className="text-sm text-red-700 dark:text-red-300">{state.message}</p>}
      </div>
      <div className="flex flex-wrap justify-end gap-2">
        <button type="button" onClick={onVazgec} disabled={pending} className={`${ikincil} disabled:opacity-60`}>Vazgeç</button>
        <button type="submit" disabled={pending} className="rounded bg-blue-700 px-4 py-2 text-sm text-white hover:bg-blue-800 disabled:opacity-60">
          {pending ? "Kaydediliyor…" : "Kaydet"}
        </button>
      </div>
    </form>
  );
}
