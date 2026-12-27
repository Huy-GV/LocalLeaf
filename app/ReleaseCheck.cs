using System.IO;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using LocalLeaf.Core;

namespace LocalLeaf;

// Exercise the published app in its actual extraction directory, without opening a user document.
internal static class ReleaseCheck
{
    public static async Task<int> RunAsync()
    {
        var profile = Directory.CreateTempSubdirectory("LocalLeaf-Check-");
        try
        {
            var window = App.CreateWindow(AppContext.BaseDirectory, profile.FullName);
            new WindowInteropHelper(window).EnsureHandle();
            var documentViewModel = window.ViewModel;
            var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            documentViewModel.OperationsViewModel.PropertyChanged += (_, _) =>
            {
                if (documentViewModel.OperationsViewModel.IsIdle && (documentViewModel.PreviewViewModel.HasPreview || documentViewModel.HasError))
                {
                    completed.TrySetResult();
                }
            };

            var editor = (TextEditor)window.FindName("Editor");
            editor.Text = Compiler.Sample("", 11);
            documentViewModel.PreviewViewModel.Render.Execute();
            await completed.Task.WaitAsync(TimeSpan.FromMinutes(3));
            await Dispatcher.Yield(DispatcherPriority.Background);
            var valid = documentViewModel.Export.CanExecute(null) && ((Image)window.PreviewPane.FindName("PageImage")).Source != null;
            if (!valid)
            {
                Console.Error.WriteLine(documentViewModel.Status);
            }

            window.Close();
            return valid ? 0 : 1;
        }
        finally
        {
            profile.Delete(true);
        }
    }
}
