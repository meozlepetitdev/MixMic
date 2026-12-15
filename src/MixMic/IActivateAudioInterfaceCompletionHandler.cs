using System.Runtime.InteropServices;

namespace MixMic;

[ComImport]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("41D949AB-9862-444A-80F6-C261334DA5EB")]
internal interface IActivateAudioInterfaceCompletionHandler
{
	void ActivateCompleted(IActivateAudioInterfaceAsyncOperation op);
}
