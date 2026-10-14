using System;

namespace MiniGameKit.UI
{
    public sealed class RelayCommand
    {
        private readonly Action execute;
        private readonly Func<bool> canExecute;

        public RelayCommand(Action execute, Func<bool> canExecute = null)
        {
            this.execute = execute ?? throw new ArgumentNullException(nameof(execute));
            this.canExecute = canExecute;
        }

        public event Action CanExecuteChanged;

        public bool CanExecute()
        {
            return canExecute == null || canExecute();
        }

        public void Execute()
        {
            if (CanExecute())
            {
                execute();
            }
        }

        public void RaiseCanExecuteChanged()
        {
            CanExecuteChanged?.Invoke();
        }
    }
}
