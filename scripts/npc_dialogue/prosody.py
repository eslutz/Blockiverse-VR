"""Offline direction for the fixed Kokoro 1.0 float export.

Pass the model's existing encoder outputs to its decoder, allowing control of
pitch on voiced syllables without resampling the speaker's formants. Neither
the model nor its runtime is included in a game build.
"""

F0 = "/encoder/Reshape_output_0"
ENERGY = "/encoder/Reshape_1_output_0"
DURATION = "/encoder/Gather_output_0"


def stages(source, folder):
    import onnx

    folder.mkdir(exist_ok=True, parents=True)
    model = onnx.load(source)
    graph = model.graph
    split = next(
        i for i, n in enumerate(graph.node) if n.name == "/decoder/decoder/Unsqueeze"
    )
    start, end = graph.node[:split], graph.node[split:]
    info = {v.name: v for v in (*graph.value_info, *graph.input, *graph.output)}
    made = {out for n in start for out in n.output}
    needed = {x for n in end for x in n.input}
    shared = sorted(made & needed)
    if F0 not in shared or ENERGY not in shared:
        raise ValueError("Unexpected encoder revision.")

    def save(name, nodes, ins, outs):
        seen = {x for n in nodes for x in n.input}
        values = [v for v in graph.initializer if v.name in seen]
        sub = onnx.helper.make_graph(nodes, name, ins, outs, values)
        part = onnx.helper.make_model(
            sub, opset_imports=model.opset_import, ir_version=model.ir_version
        )
        onnx.checker.check_model(part)
        onnx.save(part, folder / (name + ".onnx"))

    save("predict", start, graph.input, [info[key] for key in shared + [DURATION]])
    save("speak", end, [info[key] for key in shared], graph.output)


class Session:
    def __init__(self, source, folder, *, gpu=False):
        import onnxruntime as ort

        if not all((folder / f).is_file() for f in ("predict.onnx", "speak.onnx")):
            stages(source, folder)
        options = ort.SessionOptions()
        options.intra_op_num_threads = 4
        options.inter_op_num_threads = 1

        def load(name):
            providers = ["CPUExecutionProvider"]
            if gpu:
                providers.insert(0, ("CUDAExecutionProvider", {
                    "cudnn_conv_algo_search": "HEURISTIC", "use_tf32": "0",
                }))
            session = ort.InferenceSession(
                str(folder / (name + ".onnx")),
                sess_options=options,
                providers=providers,
            )
            if gpu and session.get_providers()[0] != "CUDAExecutionProvider":
                raise RuntimeError("CUDA provider unavailable")
            return session

        self.encoder = load("predict")
        self.decoder = load("speak")
        self.names = [v.name for v in self.encoder.get_outputs()]
        self.adjust = None

    def run(self, outputs, feed):
        vectors = dict(zip(self.names, self.encoder.run(None, feed), strict=True))
        timing = vectors.pop(DURATION)
        if self.adjust:
            self.adjust(vectors[F0][0], vectors[ENERGY][0], timing)
        # The decoder produces only sound. Restore the existing encoder's
        # durations as the second output for Kokoro's timed batch interface.
        audio = self.decoder.run(outputs, vectors)
        return [audio[0], timing] if outputs is None else audio


# Semitones of lift, relative inflection, emphasis at the start and end of
# the phrase, and the change of vocal effort inside voiced segments.
DELIVERY = {
    "warm": (0.15, 1.05, 0.15, -0.1, 0.06),
    "thoughtful": (-0.6, 0.93, 0.1, -0.42, -0.22),
    "concerned": (-0.18, 1.08, 0.35, -0.28, -0.13),
    "firm": (-1.35, 0.86, 1.15, -1.35, 0.52),
    "hurt": (-0.68, 1.12, 0.25, -1.45, -0.86),
    "delighted": (1.38, 1.33, 1.27, 0.38, 0.46),
    "amused": (0.47, 1.22, 0.36, 0.12, 0.14),
}


def contour(tone, accent=False, question=False):
    def adjust(freq, effort, duration):
        import numpy as np

        if len(freq) != 2 * int(duration.sum()):
            raise ValueError("Unexpected frame count in speech encoder.")
        if not np.any(freq > 60):
            return
        center = np.median(freq[freq > 60])
        t = np.linspace(0, 1, len(freq))
        lift, span, early, late, energy = DELIVERY[tone]
        shape = np.interp(
            t, [0, 0.17, 0.46, 0.79, 0.93, 1], [0, early, 0, 0.08, late, 0]
        )
        if tone == "hurt":
            shape += np.interp(
                t, [0, 0.22, 0.36, 0.63, 0.87, 1], [0, 0.7, 0.18, -0.38, -1, -0.6]
            )
        elif tone == "delighted":
            shape += np.interp(t, [0, 0.36, 0.52, 0.77, 1], [0, 0.15, -0.1, 1.1, 0.05])
        elif tone == "firm":
            shape += np.interp(t, [0, 0.15, 0.37, 0.73, 1], [0, 0.3, 0.55, -0.64, -0.2])
        if question:
            shape += np.interp(t, [0, 0.69, 0.89, 1], [0, 0, 0.64, 0.14])
        if accent:
            shape += np.interp(
                t, [0, 0.18, 0.42, 0.67, 0.89, 1], [0, 0.3, 1.25, -0.15, -0.85, 0]
            )
        # Preserve the original contour on stops and unvoiced consonants.
        weight = np.clip((freq - 42) / max(center * 0.55, 38), 0, 1)
        inflection = 12 * np.log2(np.maximum(freq, 1) / center)
        shift = weight * np.clip(lift + shape + (span - 1) * inflection, -2.2, 3.0)
        freq *= np.exp2(shift / 12)
        effort += weight * energy

    return adjust
