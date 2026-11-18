type ControlReference = {
  id: string;
  name: string | null;
  visible: boolean;
};

type LayoutReference = {
  controls: ControlReference[];
};

export function resolveCanvasControlId(layout: LayoutReference, requestedId: string): string | null;
