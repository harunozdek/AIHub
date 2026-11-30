"use server";

import { revalidatePath } from "next/cache";
import { removeMonitoredApp, updateMonitoredApp, type FieldErrors } from "@/lib/api-client";

const PAGE = "/izlenen-uygulamalar";

export type AppFormState = { errors?: FieldErrors; message?: string; saved?: string };

// Bu ekranda uygulama ekleme action'ı yoktur (Spec 0014, CB-1, E-2). Panelde ekleme yalnızca "Uygulama ekle" ekranındadır
// (`/uygulama-ekle`, Spec 0015); kurallar backend'dedir.

/** Sağlık adresinin değişimi (Spec 0005, AC-9): adres değiştiyse durum Bilinmiyor'a döner; aynı adres değişiklik sayılmaz. */
export async function uygulamaDuzenleAction(_previous: AppFormState, form: FormData): Promise<AppFormState> {
  const id = String(form.get("id") ?? "");
  const result = await updateMonitoredApp(id, String(form.get("healthUrl") ?? ""), PAGE);
  if (result.ok) {
    revalidatePath(PAGE);
    return { saved: id };
  }
  return failure(result);
}

export type RemoveState = { message?: string };

/** İzlemeden çıkarma (Spec 0005, AC-9). Zaten çıkarılmışsa liste yenilenir. */
export async function uygulamaCikarAction(_previous: RemoveState, form: FormData): Promise<RemoveState> {
  const result = await removeMonitoredApp(String(form.get("id") ?? ""), PAGE);
  if (result.ok || result.kind === "notFound") {
    revalidatePath(PAGE);
    return {};
  }
  return { message: "İşlem şu anda yapılamıyor. Lütfen biraz sonra yeniden deneyin." };
}

function failure(result: { kind: string; errors?: FieldErrors; message?: string }): AppFormState {
  if (result.kind === "validation") {
    return { errors: result.errors };
  }
  if (result.kind === "conflict") {
    return { message: result.message };
  }
  if (result.kind === "notFound") {
    revalidatePath(PAGE);
    return { message: "Uygulama artık izlenmiyor." };
  }
  return { message: "İşlem şu anda yapılamıyor. Lütfen biraz sonra yeniden deneyin." };
}
