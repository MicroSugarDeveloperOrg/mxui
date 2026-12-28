export const add = (a, b) => a + b;
export const echo = value => value;
export const object = () => ({ answer: 42 });
export const callback = action => action(42);
export const sum = bytes => { const copy = new Uint8Array(bytes.byteLength); bytes.copyTo(copy); return copy.reduce((a, b) => a + b, 0); };
export function drawPacket(numbers, resources) {
    const bytes = new Uint8Array(numbers.byteLength);
    numbers.copyTo(bytes);
    const values = new Float64Array(bytes.buffer);
    const observed = `${values.join(',')}:${resources[0].answer}`;
    values[1] = -2.75;
    numbers.set(bytes);
    return observed;
}
export const promise = value => Promise.resolve(value);
export const fail = () => { throw new Error('Expected interop exception.'); };
export const report = value => { document.body.dataset.result = value; document.getElementById('result').textContent = value; };
