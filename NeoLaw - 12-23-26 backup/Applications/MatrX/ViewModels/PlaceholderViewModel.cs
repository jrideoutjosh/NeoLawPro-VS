using System.Windows.Input;
using System.Linq;
using System.Runtime.CompilerServices;
using System.ComponentModel;
using System.Collections.Generic;
using System;
namespace MatrX.ViewModels
{
    public class PlaceholderViewModel : ViewModelBase
    {
        private string _message;
        
        public string Message
        {
            get => _message;
            set => SetProperty(ref _message, value);
        }
        
        public PlaceholderViewModel(string message)
        {
            _message = message;
        }
    }
}
