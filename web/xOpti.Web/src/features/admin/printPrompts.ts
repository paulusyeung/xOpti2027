/** Number-prompt print dialogs shared by Special Reports and the topbar shortcuts. */
export type PrintPromptKind = 'order' | 'invoice' | 'claim'

/** Open the inline preview so the PDF viewer's Save button uses the report name. */
export function openPdfPreview(url: string): void {
  const preview = window.open(url, '_blank')
  if (preview) {
    preview.opener = null
    preview.focus()
    return
  }
  // A pop-up blocker can reject a window opened after the await.
  const link = document.createElement('a')
  link.href = url
  link.target = '_blank'
  link.rel = 'noopener'
  link.click()
}

export async function problemMessage(response: Response, fallback: string): Promise<string> {
  try {
    const problem = await response.json() as { detail?: string; title?: string }
    return problem.detail || problem.title || fallback
  } catch {
    return fallback
  }
}
