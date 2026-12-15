using System.Runtime.InteropServices;
using System.Threading;

namespace MixMic;

[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
internal class ActivationHandler : IActivateAudioInterfaceCompletionHandler, IAgileObject
{
	public readonly ManualResetEvent Done = new ManualResetEvent(initialState: false);

	public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation op)
	{
		Done.Set();
	}
}
