using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;

using MatrX.ViewModels;

namespace MatrX.Views
{
    /// <summary>
    /// Interaction logic for ContactsView.xaml
    /// </summary>
    public partial class ContactsView : UserControl
    {
        public ContactsView()
        {
            InitializeComponent();
            
            // Set the DataContext to an instance of ContactsViewModel
            this.DataContext = new ContactsViewModel();
        }
    }
}
