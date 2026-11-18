const ordinalCellId = /^ChapterCell\.(Number|Time|Name|Frames)\.(\d+)$/;
const numberCellPrefix = 'ChapterCell.Number.';

export function resolveCanvasControlId(layout, requestedId) {
  const match = ordinalCellId.exec(requestedId);
  if (!match) return requestedId;

  const ordinal = match[2];
  const numberCell = layout.controls.find(control =>
    control.id.startsWith(numberCellPrefix) && control.visible && control.name === ordinal);
  if (!numberCell) return null;

  const chapterId = numberCell.id.slice(numberCellPrefix.length);
  return `ChapterCell.${match[1]}.${chapterId}`;
}
