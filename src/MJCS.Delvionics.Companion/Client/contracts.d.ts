/** Layout version 1 is the only data written to exported dashboard files. */
interface DeckTile {
    kind: 'widget' | 'action';
    key: string;
    label: string;
    icon: string;
    width: number;
    color: number;
    height?: number;
}
interface DeckPage {
    name: string;
    icon: string;
    tiles: DeckTile[];
}
interface DeckLayout {
    version: 1;
    pages: DeckPage[];
}
interface LayoutResponse {
    revision: number;
    layout: DeckLayout | null;
}
type NumericKey = { [K in keyof DeckState]-?: NonNullable<DeckState[K]> extends number ? K : never }[keyof DeckState];
type BooleanKey = { [K in keyof DeckState]-?: NonNullable<DeckState[K]> extends boolean ? K : never }[keyof DeckState];
type StringKey = { [K in keyof DeckState]-?: NonNullable<DeckState[K]> extends string ? K : never }[keyof DeckState];
type Reading = [label: string, key: NumericKey, unit: string, decimals?: number];
type Meter = [label: string, icon: string, key: NumericKey, color: string];
type ActionControl = [label: string, icon: string, action: string, state?: keyof DeckState, off?: string, on?: string];
interface WidgetUi {
    paths: Record<string, string>;
    icon(key: string): string;
    meters: Meter[];
    keys: ActionControl[];
    modes: ActionControl[];
    vitals: Meter[];
    readings: Reading[];
    surroundings: Reading[];
    instruments: Reading[];
    powerGroups: [label: string, key: BooleanKey, icon?: string][];
    panelLamps: [string, StringKey][];
    lamps: [label: string, key: BooleanKey, icon?: string][];
    gauge(index: number): void;
    showInstruments(): void;
    available(name: string): boolean;
    format(value: unknown, unit?: string, decimals?: number): string;
}
interface LayoutUi {
    icon(key: string): string;
    icons: string[];
    snapshot(): DeckState;
    page(): number;
    remembered(): boolean;
    render(): void;
    toast(message: string): void;
}
interface EditorCallbacks {
    save(layout: DeckLayout, active: number): Promise<void>;
    cancel(): void;
    importFile(file: File | undefined): Promise<DeckLayout>;
    exportFile(layout: DeckLayout): void;
    defaults(): DeckLayout;
    templates(): DeckPage[];
    icon(key: string): string;
    icons: string[];
    snapshot(): DeckState;
}
interface CustomButton {
    action: string;
    label: string;
    icon: string;
}
interface FlightProfile {
    id: string;
    name: string;
    ship: string;
    role: string;
    layout: DeckLayout;
}
interface AlertRule {
    enabled: boolean;
    threshold: number;
}
type TransportState = 'connecting' | 'live' | 'reconnecting' | 'unauthorized' | 'unpaired';
interface ConnectionDiagnosis {
    telemetry: 'needs-passphrase' | 'rejected' | 'waiting' | 'connected';
    availableActions: number;
}
interface BeforeInstallPromptEvent extends Event {
    prompt(): Promise<void>;
    userChoice: Promise<{ outcome: 'accepted' | 'dismissed'; platform: string }>;
}
interface WindowEventMap {
    beforeinstallprompt: BeforeInstallPromptEvent;
}
interface Navigator {
    readonly standalone?: boolean;
}
interface Window {
    deckWidgets: ReturnType<typeof createWidgets>;
    deckEditor: ReturnType<typeof createEditor>;
    deckLayouts: ReturnType<typeof createLayouts>;
    deckAccessibility: ReturnType<typeof createAccessibility>;
    deckFlightTools: ReturnType<typeof createFlightTools>;
    delvionicsApp: ReturnType<typeof createApp>;
    delvionicsCustom: CustomButtons;
    deckConnection: { diagnostics(): Promise<ConnectionDiagnosis> };
    sendAction(name: string): Promise<void>;
    options(message?: string): void;
    render(): void;
    update(next: DeckState): void;
    game(): void;
    toast(message: string): void;
    initializeLayouts(remembered: () => boolean): void;
    webkitAudioContext?: typeof AudioContext;
}
declare const deckWidgets: Window['deckWidgets'];
declare const deckLayouts: Window['deckLayouts'];
declare const toast: Window['toast'];
declare const options: Window['options'];
declare const update: Window['update'];
declare const render: Window['render'];
declare const game: Window['game'];
declare const sendAction: Window['sendAction'];
declare const initializeLayouts: Window['initializeLayouts'];

/** Known static markup selectors. Optional views still check existence at runtime. */
type DeckElement<S extends string> = S extends 'dialog'
    ? HTMLDialogElement
    : S extends 'canvas' | '#trace'
      ? HTMLCanvasElement
      : S extends 'input' | '#ed-label' | '#customFilter' | '#customName' | '#renameInput'
        ? HTMLInputElement
        : S extends 'select' | '#customAction' | '#customIcon'
          ? HTMLSelectElement
          : S extends '#customSave'
            ? HTMLButtonElement
            : S extends 'button' | '#layout-edit' | '#ed-undo' | '#ed-save' | '#settings'
              ? HTMLButtonElement
              : HTMLElement;

interface TileDrag {
    id: number;
    i: number;
    b: HTMLButtonElement;
    x: number;
    y: number;
    r: DOMRect;
    ghost?: HTMLButtonElement;
    dest?: HTMLElement | null;
}
type WidgetDisplay = (value: unknown, sample?: DeckState) => unknown;
interface WidgetDefinition {
    tile: DeckTile;
    display: WidgetDisplay;
    ink?: string;
    gauge?: number;
    lamp?: boolean;
    instrument?: boolean;
}
interface ActionDefinition {
    tile: DeckTile;
    state?: keyof DeckState;
    off?: string;
    on?: string;
}
interface MeterNodes {
    name: HTMLElement;
    value: HTMLElement;
    bar: HTMLElement;
}
interface WidgetNodes {
    name?: HTMLElement;
    value?: HTMLElement;
    bar?: HTMLElement;
    rows?: (MeterNodes & { key: NumericKey })[];
}
interface FocusSnapshot {
    el: HTMLElement;
    id: string;
    tag: string;
    label: string | null;
    text: string | null;
    data: DOMStringMap;
    index: number;
}