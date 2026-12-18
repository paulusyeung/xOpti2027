import { onBeforeUnmount } from 'vue'

/**
 * Makes a dialog card draggable from its title bar. Apply `onDragStart`
 * to the handle and put `draggable-dialog` on the card.
 */
export function useDialogDrag(): {
  onDragStart: (event: MouseEvent) => void
  reset: () => void
} {
  let dragCard: HTMLElement | null = null
  let startX = 0
  let startY = 0
  let offsetX = 0
  let offsetY = 0

  function onDragMove(event: MouseEvent): void {
    if (!dragCard) return
    offsetX = event.clientX - startX
    offsetY = event.clientY - startY
    dragCard.style.transform = `translate(${offsetX}px, ${offsetY}px)`
  }

  function onDragEnd(): void {
    document.removeEventListener('mousemove', onDragMove)
    document.removeEventListener('mouseup', onDragEnd)
    dragCard = null
  }

  function onDragStart(event: MouseEvent): void {
    if ((event.target as HTMLElement).closest('button')) return
    dragCard = (event.currentTarget as HTMLElement).closest<HTMLElement>('.draggable-dialog')
    if (!dragCard) return
    startX = event.clientX - offsetX
    startY = event.clientY - offsetY
    document.addEventListener('mousemove', onDragMove)
    document.addEventListener('mouseup', onDragEnd)
  }

  function reset(): void {
    offsetX = 0
    offsetY = 0
    if (dragCard) dragCard.style.transform = ''
  }

  onBeforeUnmount(onDragEnd)
  return { onDragStart, reset }
}
