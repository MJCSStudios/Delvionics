type TestRegister = (name: string, body: () => unknown) => void;
/** Minimal worker event used by the isolated VM; deliberately not a full browser event. */
interface WorkerTestEvent {
    request?: Request;
    response?: Promise<Response>;
    waitUntil(value: Promise<unknown>): void;
    respondWith(value: Promise<Response>): void;
}